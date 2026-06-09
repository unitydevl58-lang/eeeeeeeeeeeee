using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>
/// Sends user text or speech commands to Gemini and forwards JSON geometry commands to GeometryManager.
/// </summary>
public class GeminiConnection : MonoBehaviour
{
    [Header("API Settings")]
    [Tooltip("Optional API key override for OpenAI-compatible endpoints. LOCAL_LLM_API_KEY and GEMINI_API_KEY are used as fallbacks.")]
    [FormerlySerializedAs("apiKey")]
    [SerializeField] private string apiKey = "";

    [Header("Local LLM Settings")]
    [Tooltip("OpenAI-compatible local endpoint. LM Studio default is http://localhost:1234/v1/chat/completions.")]
    [SerializeField] private string localAiUrl = DefaultLocalAiUrl;

    [Tooltip("Model id sent to the OpenAI-compatible local endpoint.")]
    [SerializeField] private string localModel = "local-model";

    [Tooltip("Sampling temperature for the local model.")]
    [SerializeField, Range(0f, 1f)] private float localTemperature = 0.4f;

    [Tooltip("Maximum output tokens requested from the local model.")]
    [SerializeField, Range(256, 8192)] private int localMaxOutputTokens = 4096;

    [Tooltip("Maximum time in seconds to wait for a response. Increase for local thinking models (e.g. Gemma 4, DeepSeek-R1).")]
    [FormerlySerializedAs("istekZamanAsimi")]
    [SerializeField] private float requestTimeoutSeconds = 120f;

    [Header("System References")]
    [Tooltip("Component responsible for parsing JSON and generating voxel geometry.")]
    [FormerlySerializedAs("geometryManager")]
    [SerializeField] private GeometryManager geometryManager;

    [Header("UI References")]
    [Tooltip("Input field that contains the user's text command.")]
    [FormerlySerializedAs("kullaniciGirdiAlani")]
    [SerializeField] private TMP_InputField userInputField;

    [Tooltip("Send button disabled while a request is running.")]
    [FormerlySerializedAs("gonderButonu")]
    [SerializeField] private Button sendButton;

    [Tooltip("Text field used for loading, warning, and error messages.")] 
    [FormerlySerializedAs("durumMesajiMetni")]
    [SerializeField] private TMP_Text statusMessageText;

    [Tooltip("Text field for AI mentor feedback (the Turkish explanation before the JSON). Assign 'Bilgi' from the Canvas.")]
    [SerializeField] private TMP_Text feedbackText;

    [Header("Rate Limit Protection")]
    [Tooltip("Minimum delay between requests, in seconds.")]
    [FormerlySerializedAs("isteklerArasiMinBeklemeSn")]
    [SerializeField] private float minSecondsBetweenRequests = 3f;

    [Tooltip("Automatic retry delay for HTTP 429 responses. 0 disables automatic retry.")]
    [FormerlySerializedAs("otomatikRetryBeklarme")]
    [SerializeField] private float automaticRetryDelaySeconds = 0f;

    private const string ApiKeyEnvironmentVariable = "GEMINI_API_KEY";
    private const string LocalApiKeyEnvironmentVariable = "LOCAL_LLM_API_KEY";
    private const string DefaultLocalAiUrl = "http://localhost:1234/v1/chat/completions";

    private const int MaxAutomaticRetryAttempts = 1;
    private const float ServiceUnavailableRetryDelaySeconds = 2f;

    /// <summary>
    /// System instruction that defines the Creative Architecture Mentor persona and technical constraints.
    /// </summary>
    private const string SystemInstruction =
        "You are the 'Creative Architecture Mentor', an AI integrated into a Mixed Reality (MR) app. Your goal is to teach basic 3D design principles to verbal-learning youth by helping them build cumulative 3D structures using simple voxel primitives. (Reference: ISAS 2018 - Kasap & Turkmen)\n" +
        "\n" +
        "=== 1. SCENE MANAGEMENT (ADDITIVE MODE) ===\n" +
        "The Unity scene is ADDITIVE — each response ADDS new objects to the existing scene without erasing what's already there.\n" +
        "- OUTPUT ONLY NEW OBJECTS you are adding in this response. Do NOT repeat previously created objects.\n" +
        "- The current scene state is injected in the user message as [SCENE STATE]. Read it to know where things are.\n" +
        "- Position NEW objects relative to existing ones so they represent the chosen Wong interaction.\n" +
        "- The user can reset the scene by saying 'temizle' or 'reset' — this is handled by the app automatically.\n" +
        "\n" +
        "=== 2. SUPPORTED GEOMETRY & BASIC FORMS ===\n" +
        "- Supported volume shapes: 'cube', 'sphere', 'cylinder', 'triangularPrism'.\n" +
        "- Map ISAS 2018 surface forms like this: square/rectangle/kare/dikdortgen -> cube with non-uniform scale; circle/daire -> cylinder; triangle/ucgen -> triangularPrism.\n" +
        "- No pyramid/cone. Simulate a roof with a rotated/scaled cube or triangularPrism.\n" +
        "- 'subdivision' (1-10): 1=blocky, 8-10=smooth.\n" +
        "- 'rotation': Euler angles [x, y, z] in degrees. Use to tilt objects for form interactions.\n" +
        "- 'scale': MUST be an array [x, y, z]. Use non-uniform scales like [2.0, 0.1, 1.0] for table tops.\n" +
        "- UNITY AXES: Y is UP (height), X is RIGHT/LEFT (width), Z is FORWARD/BACKWARD (depth).\n" +
        "- CRITICAL CONSTRUCTION RULES for compound objects (table/chair/house):\n" +
        "  * Always use subdivision: 1 for structural parts (legs, walls, beams) to avoid visual slicing artifacts.\n" +
        "  * For a table: table top at position Y = legHeight/2 + topThickness/2. Legs centered at Y = legHeight/2.\n" +
        "  * Example table top: scale [2.0, 0.1, 1.0] at position [0, 0.55, 0]. Legs: scale [0.1, 1.0, 0.1] at Y=0.5.\n" +
        "  * For a doghouse (köpek kulübesi): Create 3 walls resting on ground (Y=0.5). Add a 2-piece pitched roof. Left roof: position [-0.32, 1.2, 0], scale [1.0, 0.1, 1.2], rotation [0, 0, 45]. Right roof: position [0.32, 1.2, 0], scale [1.0, 0.1, 1.2], rotation [0, 0, -45].\n" +
        "  * For 'touching' (union) compound objects, compute positions so surfaces are exactly flush (zero gap).\n" +
        "- Colors (English or Turkish): red/kirmizi, blue/mavi, yellow/sari, green/yesil, white/beyaz, black/siyah, orange/turuncu, purple/mor, pink/pembe, cyan, gray/gri, brown/kahverengi.\n" +
        "\n" +
        "=== 3. WONG (1969) - 8 FORM INTERACTIONS ===\n" +
        "When placing 2+ objects, always pick ONE interaction. Set 'formInteraction' in JSON and explain it in Turkish.\n" +
        "Valid values:\n" +
        "- 'detachment'  : Kopma - forms near each other but spatially separated, each keeps its boundary.\n" +
        "- 'touching'    : Temas Etme - forms share a border but don't enter each other's space.\n" +
        "- 'overlapping' : Ortusme - one form visually covers part of another (top-bottom). Use rotation+position.\n" +
        "- 'penetration' : Ice Girme - both forms fully visible, boundaries cross, no priority. Overlap positions.\n" +
        "- 'union'       : Birlesme - forms merge into one larger mass. Position them flush/adjacent.\n" +
        "- 'subtraction' : Eksilme - runtime CSG subtraction (carved mesh, acetate material).\n" +
        "- 'intersection': Kesisme - runtime CSG intersection (shared volume mesh, white material).\n" +
        "- 'coinciding'  : Denk Gelme - identical position, forms read as one. Use slightly different colors.\n" +
        "\n" +
        "=== 4. BASIC DESIGN PRINCIPLES FROM THE ISAS 2018 EXERCISE ===\n" +
        "Explain them in Turkish AND include them in JSON as 'designPrinciple' and 'subPrinciple'.\n" +
        "- 'harmony'    / Uyum-Harmoni       -> sub: 'rhythm', 'repetition', 'continuity'\n" +
        "- 'balance'    / Denge               -> sub: 'symmetry', 'asymmetry', 'radial'\n" +
        "- 'hierarchy'  / Hiyerarsi           -> sub: 'trees', 'clusters', 'weight'\n" +
        "- 'proportion' / Proporsiyon         -> sub: 'size', 'ratio', 'parts'\n" +
        "- 'dominance'  / Hakimiyet-Vurgu     -> sub: 'form', 'color', 'emphasis_size'\n" +
        "- 'contrast'   / Benzerlik-Karsitlik -> sub: 'value', 'line', 'shape_contrast'\n" +
        "\n" +
        "=== 5. CHING (2014) - 5 ORGANIZATION SCHEMAS ===\n" +
        "Explain in Turkish AND include it in JSON as 'organizationSchema'.\n" +
        "- 'central'   : Merkezi  - dominant center form surrounded by others.\n" +
        "- 'linear'    : Cizgisel - forms arranged in a line/sequence.\n" +
        "- 'radial'    : Isinsal  - forms radiating from a center point.\n" +
        "- 'clustered' : Kumeli   - forms grouped by similarity/function.\n" +
        "- 'grid'      : Gridal   - forms on a regular grid.\n" +
        "\n" +
        "=== 6. MANDATORY RESPONSE FORMAT ===\n" +
        "Your response MUST have exactly TWO parts:\n" +
        "\n" +
        "PART 1 - TURKISH MENTOR FEEDBACK (always write this FIRST, before any JSON):\n" +
        "A short encouraging Turkish paragraph that MUST name:\n" +
        "  (a) The Wong interaction chosen and WHY.\n" +
        "  (b) The Ching principle + sub-principle and what it teaches.\n" +
        "  (c) The organization schema used.\n" +
        "\n" +
        "PART 2 - JSON (after the text, inside ```json fences) — choose ONE of these formats:\n" +
        "\n" +
        "FORMAT A — ADDING new objects to the scene (user asks to create, yap, oluştur, çiz, inşa et, ekle):\n" +
        "Output a plain JSON array containing ONLY the new objects.\n" +
        "```json\n" +
        "[ { \"action\": \"create\", \"shape\": \"sphere\", \"subdivision\": 8, \"color\": \"blue\", \"position\": [0.6, 0, 0], \"scale\": [1.0, 1.0, 1.0], \"rotation\": [0,0,0], \"formInteraction\": \"detachment\", \"organizationSchema\": \"linear\", \"designPrinciple\": \"harmony\", \"subPrinciple\": \"repetition\" } ]\n" +
        "```\n" +
        "\n" +
        "FORMAT B — REARRANGING existing objects (user asks to make them touch, overlap, move closer, birleştir, yaklaştır, temas ettir vs):\n" +
        "Output a JSON OBJECT with \"rebuildScene\": true and ALL objects (existing + any new) at their NEW positions.\n" +
        "The app will clear the scene and rebuild it from your list.\n" +
        "```json\n" +
        "{ \"rebuildScene\": true, \"objects\": [\n" +
        "  { \"action\": \"create\", \"shape\": \"cube\",   \"subdivision\": 1, \"color\": \"white\", \"position\": [-0.3, 0, 0], \"scale\": [1.0, 1.0, 1.0], \"rotation\": [0,0,0], \"formInteraction\": \"touching\", \"organizationSchema\": \"linear\", \"designPrinciple\": \"balance\", \"subPrinciple\": \"symmetry\" },\n" +
        "  { \"action\": \"create\", \"shape\": \"sphere\", \"subdivision\": 8, \"color\": \"blue\",  \"position\": [0.3, 0, 0],  \"scale\": [1.0, 1.0, 1.0], \"rotation\": [0,0,0], \"formInteraction\": \"touching\", \"organizationSchema\": \"linear\", \"designPrinciple\": \"balance\", \"subPrinciple\": \"symmetry\" }\n" +
        "] }\n" +
        "```\n" +
        "Use the [SCENE STATE] from the user message to know existing positions when choosing FORMAT B.\n" +
        "IMPORTANT: scale [x,y,z] means EXACT SIZE IN METERS. scale [1.0,1.0,1.0] = 1m cube. scale [2.0,0.1,1.0] = 2m wide, 0.1m thick, 1m deep.\n" +
        "IMPORTANT: For 'touching', place object centers so they are exactly half their combined sizes apart. Two 1m cubes touching: centers 1.0m apart. A 1.5m leg touching a 0.1m thick table top: leg center at Y=0.75, top center at Y=1.55 (leg_half + top_half = 0.75+0.05=0.8m gap between centers... actually: leg top at Y=1.5, top bottom at Y=1.5, top center at Y=1.55).\n" +
        "IMPORTANT: Commands like 'yaklasır', 'daha yakın', 'birleştir', 'overlap', 'closer', 'move together', 'temas' — ALWAYS use FORMAT B (rebuildScene:true) with formInteraction='touching'.\n" +
        "\n" +
        "FORMAT C — BINARY PARTITION (user asks 'ikiye böl', '2ye böl', 'divide into two', 'split in half', 'ayır'):\n" +
        "Output normal ```json, NOT spatialop. Add a partition object so Unity builds two visible halves.\n" +
        "```json\n" +
        "[ { \"action\": \"create\", \"shape\": \"cube\", \"subdivision\": 1, \"color\": \"white\", \"position\": [0,0,0], \"scale\": [1,1,1], \"rotation\": [0,0,0], \"formInteraction\": \"detachment\", \"organizationSchema\": \"central\", \"designPrinciple\": \"contrast\", \"subPrinciple\": \"parts\", \"partition\": { \"enabled\": true, \"axis\": \"x\", \"gap\": 0.06 } } ]\n" +
        "```\n" +
        "If the user says only 'bunu ikiye böl' and [SCENE STATE] has an existing object, rebuild that existing object with partition enabled.\n" +
        "\n" +
        "FORMAT D — SPATIAL OPERATIONS (user asks to physically fragment, parçala, patlat, shatter, explode):\n" +
        "Output a spatialop JSON block targeting the object name or 'all' to fragment the whole scene.\n" +
        "```spatialop\n" +
        "{ \"operation\": \"fragmentation\", \"targetA\": \"all\" }\n" +
        "```\n" +
        "Position objects so they PHYSICALLY represent the chosen interaction. Now wait for the user's command.";

    private bool isRequestInProgress;
    private float lastRequestTime = -999f;
    private CancellationTokenSource cancellationSource;

    // ── HUD-injected references (set by GlobalHUDManager after each scene load) ──
    private TMP_InputField _hudInputField;
    private TMP_Text       _hudStatusText;
    private TMP_Text       _hudFeedbackText;

    /// <summary>
    /// Called by GlobalHUDManager to inject its embedded UI references into this component.
    /// Overrides the Inspector-serialized fields only when non-null values are supplied.
    /// </summary>
    public void SetHUDReferences(TMP_InputField input, TMP_Text status, TMP_Text feedback)
    {
        _hudInputField   = input;
        _hudStatusText   = status;
        _hudFeedbackText = feedback;
        // Mirror into the serialized slots so existing code paths work unchanged
        if (input   != null) userInputField    = input;
        if (status  != null) statusMessageText = status;
        if (feedback != null) feedbackText     = feedback;
        Debug.Log("[GeminiConnection] HUD references wired.");
    }

    /// <summary>
    /// Entry point called by GlobalHUDManager's Send button / Enter key.
    /// Delegates to the same async pipeline used by SubmitTextInput().
    /// </summary>
    public async void SubmitFromHUD(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (isRequestInProgress)
        {
            ShowStatus("Önceki istek bitmedi. Lütfen bekleyin.", StatusType.Warning);
            return;
        }
        await ProcessPromptAsync(text);
    }

    /// <summary>
    /// PHYSICS FEEDBACK LOOP: sends spatial operation results back to the LLM
    /// (e.g., after fragmentation, CSG union) so the AI can continue its context.
    /// Mapped to: Wong – Fragmentation, Union/Birleşme, Subtraction/Eksilme callbacks.
    /// </summary>
    public async void SendPhysicsResultToLLM(string resultSummary)
    {
        if (string.IsNullOrWhiteSpace(resultSummary)) return;
        string feedbackPrompt = $"[PHYSICS RESULT] {resultSummary}\n" +
            "Briefly acknowledge in Turkish and suggest next spatial operation (Wong principle).";
        await ProcessPromptAsync(feedbackPrompt, applyGeometry: false);
    }

    /// <summary>
    /// Resets serialized field defaults when the component is added or Reset is clicked in the Inspector.
    /// This ensures the timeout is 120 s even on existing scenes that serialized the old 10 s value.
    /// </summary>
    private void Reset()
    {
        requestTimeoutSeconds = 120f;
    }

    /// <summary>
    /// Initializes the UI status field.
    /// </summary>
    private void Start()
    {
        // Guard: if an old scene serialized a very short timeout, enforce a minimum so thinking
        // models (Gemma 4, DeepSeek-R1, etc.) have enough time to finish reasoning + output.
        if (requestTimeoutSeconds < 60f)
        {
            Debug.LogWarning($"[GeminiConnection] requestTimeoutSeconds ({requestTimeoutSeconds}s) is very low for a thinking model. " +
                             "Clamping to 120s. Update the Inspector field to silence this warning.");
            requestTimeoutSeconds = 120f;
        }

        ShowStatus("");
    }

    /// <summary>
    /// Cancels any in-flight request when the component is destroyed.
    /// </summary>
    private void OnDestroy()
    {
        cancellationSource?.Cancel();
        cancellationSource?.Dispose();
    }

    /// <summary>
    /// Reads the UI input field and submits the user's command to Gemini.
    /// Bind this method to the send button in new scenes.
    /// </summary>
    public async void SubmitTextInput()
    {
        if (isRequestInProgress)
        {
            Debug.LogWarning("[GeminiConnection] A request is already running.");
            return;
        }

        string userPrompt = userInputField != null ? userInputField.text.Trim() : "";
        if (string.IsNullOrEmpty(userPrompt))
        {
            ShowStatus("Lütfen bir komut girin.", StatusType.Warning);
            return;
        }

        await ProcessPromptAsync(userPrompt);
    }

    /// <summary>
    /// Submits speech-recognized text to Gemini.
    /// Bind this method to speech systems or keyword recognizers.
    /// </summary>
    public async void SubmitSpeechInput(string recognizedText)
    {
        if (isRequestInProgress)
        {
            Debug.LogWarning("[GeminiConnection] Speech input skipped because a request is already running.");
            return;
        }

        if (string.IsNullOrWhiteSpace(recognizedText))
            return;

        Debug.Log($"[GeminiConnection] Speech command received: \"{recognizedText}\"");
        await ProcessPromptAsync(recognizedText);
    }

    /// <summary>
    /// Backward-compatible wrapper for existing UnityEvent bindings.
    /// Prefer SubmitTextInput in new code.
    /// </summary>
    [Obsolete("Use SubmitTextInput instead.")]
    public void ArayuzdenGelenIstegiIsle()
    {
        SubmitTextInput();
    }

    /// <summary>
    /// Backward-compatible wrapper for existing speech bindings.
    /// Prefer SubmitSpeechInput in new code.
    /// </summary>
    [Obsolete("Use SubmitSpeechInput instead.")]
    public void SesDenGelenIstegiIsle(string sestenGelenMetin)
    {
        SubmitSpeechInput(sestenGelenMetin);
    }

    /// <summary>
    /// Editor test command for creating a red voxel cube.
    /// </summary>
    [ContextMenu("Test: Create Red Cube")]
    public async void TestCreateRedCube()
    {
        await ProcessPromptAsync("Create a red cube divided into three voxels per axis.");
    }

    /// <summary>
    /// Editor test command for validating cube, sphere, and cylinder generation together.
    /// </summary>
    [ContextMenu("Test: Create Multiple Objects")]
    public async void TestCreateMultipleObjects()
    {
        await ProcessPromptAsync("Create a blue cube on the left, a green sphere on the right, and a yellow cylinder in the center.");
    }

    /// <summary>
    /// Backward-compatible wrapper for the old context menu method.
    /// </summary>
    [Obsolete("Use TestCreateRedCube instead.")]
    public void TestEt()
    {
        TestCreateRedCube();
    }

    /// <summary>
    /// Backward-compatible wrapper for the old context menu method.
    /// </summary>
    [Obsolete("Use TestCreateMultipleObjects instead.")]
    public void TestCokluNesne()
    {
        TestCreateMultipleObjects();
    }

    /// <summary>
    /// Coordinates cooldown, timeout, Gemini transport, and scene application.
    /// </summary>
    private async Task ProcessPromptAsync(string userPrompt, bool applyGeometry = true)
    {
        string normalizedPrompt = NormalizeUserPrompt(userPrompt);
        SymbolicAnalysisResult symbolicAnalysis = new KeywordSymbolicInputAnalyzer().Analyze(normalizedPrompt);
        string promptKey = TextNormalizer.NormalizeKey(normalizedPrompt);
        bool bypassCooldown = applyGeometry &&
                              (IsResetCommand(normalizedPrompt) || IsLocalSpatialCommandCandidate(promptKey, symbolicAnalysis));

        if (!bypassCooldown && !CanStartRequest())
            return;

        string resolvedApiKey = ResolveApiKey();

        BeginLoadingState();
        lastRequestTime = bypassCooldown ? -999f : Time.realtimeSinceStartup;

        try
        {
            cancellationSource = new CancellationTokenSource();
            cancellationSource.CancelAfter(TimeSpan.FromSeconds(requestTimeoutSeconds));

            // Handle reset commands locally — no AI call needed.
            if (IsResetCommand(normalizedPrompt))
            {
                geometryManager?.ResetScene();
                ShowStatus("Sahne temizlendi. Yeni bir tasarıma başlayabilirsiniz!");
                return;
            }

            if (applyGeometry && TryHandleLocalSpatialCommand(normalizedPrompt, symbolicAnalysis))
                return;

            if (applyGeometry && TryHandleDemoFallbackCommand(normalizedPrompt, symbolicAnalysis))
                return;

            // Handle Abstract City trigger locally
            if (IsAbstractCityCommand(normalizedPrompt))
            {
                if (ShowcaseGenerator.Instance != null && geometryManager != null)
                {
                    ShowcaseGenerator.Instance.GenerateAbstractCity(geometryManager.transform);
                    
                    // Add it to the director if it exists
                    var director = FindAnyObjectByType<ShowcaseDirector>();
                    if (director != null)
                    {
                        director.AddScene(geometryManager.transform.GetChild(geometryManager.transform.childCount - 1));
                    }
                    ShowStatus("Soyut Şehir (Abstract City) oluşturuldu!");
                }
                return;
            }

            // Handle Radial Monument trigger locally
            if (IsRadialMonumentCommand(normalizedPrompt))
            {
                if (ShowcaseGenerator.Instance != null && geometryManager != null)
                {
                    ShowcaseGenerator.Instance.GenerateRadialBalance(geometryManager.transform);
                    
                    var director = FindAnyObjectByType<ShowcaseDirector>();
                    if (director != null)
                    {
                        director.AddScene(geometryManager.transform.GetChild(geometryManager.transform.childCount - 1));
                    }
                    ShowStatus("Işınsal Denge (Radial Balance) anıtı oluşturuldu!");
                }
                return;
            }

            // Handle Deconstruction trigger locally
            if (IsDeconstructionCommand(normalizedPrompt))
            {
                if (ShowcaseGenerator.Instance != null && geometryManager != null)
                {
                    ShowcaseGenerator.Instance.GenerateDeconstruction(geometryManager.transform);
                    
                    var director = FindAnyObjectByType<ShowcaseDirector>();
                    if (director != null)
                    {
                        director.AddScene(geometryManager.transform.GetChild(geometryManager.transform.childCount - 1));
                    }
                    ShowStatus("Parçalanma ve Süreklilik (Deconstruction) anıtı oluşturuldu!");
                }
                return;
            }

            string promptWithLocalHints = BuildPromptWithLocalHints(normalizedPrompt, symbolicAnalysis);
            string commandJson = await SendPromptToGeminiAsync(promptWithLocalHints, resolvedApiKey, cancellationSource.Token);
            if (string.IsNullOrEmpty(commandJson))
                return;

            // Strip out <think>...</think> blocks from reasoning models (e.g., DeepSeek-R1)
            int thinkStart = commandJson.IndexOf("<think>", StringComparison.OrdinalIgnoreCase);
            if (thinkStart >= 0)
            {
                int thinkEnd = commandJson.IndexOf("</think>", thinkStart, StringComparison.OrdinalIgnoreCase);
                if (thinkEnd >= 0)
                {
                    commandJson = commandJson.Remove(thinkStart, thinkEnd + 8 - thinkStart).Trim();
                }
                else
                {
                    commandJson = commandJson.Substring(0, thinkStart).Trim();
                }
            }

            if (string.IsNullOrWhiteSpace(commandJson))
            {
                ShowStatus("Model sadece düşünme süreci üretti, asıl cevabı veremedi.", StatusType.Warning);
                return;
            }

            Debug.Log($"[GeminiConnection] Cleaned command JSON:\n{commandJson}");

            // Truncation Detection: If the model started writing JSON but got cut off
            if (commandJson.Contains("```json") && !commandJson.EndsWith("```") && !commandJson.Contains("]\n```") && !commandJson.Contains("}\n```"))
            {
                if (commandJson.LastIndexOf("```json") > commandJson.LastIndexOf("```", commandJson.Length - 4))
                {
                    ShowStatus("Yapay zeka yanıtı yarıda kesildi! (Token limiti). Lütfen LM Studio ayarlarından Max Tokens sınırını artırın.", StatusType.Error);
                    Debug.LogWarning("[GeminiConnection] The response was truncated. LM Studio max_tokens limit reached.");
                    // We still try to apply what we can, but it will likely fail JSON parsing.
                }
            }

            if (applyGeometry)
            {
                ApplyGeometryCommand(commandJson, symbolicAnalysis);
            }
            else
            {
                string feedback = ExtractFeedbackMessage(commandJson);
                if (!string.IsNullOrEmpty(feedback) && feedbackText != null)
                    feedbackText.text = feedback;

                ShowStatus("");
            }
        }
        catch (OperationCanceledException)
        {
            Debug.LogWarning("[GeminiConnection] Request timed out or was cancelled.");
            ShowStatus($"Bağlantı zaman aşımı ({requestTimeoutSeconds}s). İnternet bağlantısını kontrol edin.", StatusType.Error);
        }
        catch (Exception exception)
        {
            Debug.LogError($"[GeminiConnection] Unexpected error: {exception.Message}");
            ShowStatus("Beklenmeyen bir hata oluştu.", StatusType.Error);
        }
        finally
        {
            EndLoadingState();
            cancellationSource?.Dispose();
            cancellationSource = null;
        }
    }

    private void ApplyGeometryCommand(string commandJson, SymbolicAnalysisResult symbolicAnalysis)
    {
        if (geometryManager == null)
            geometryManager = FindAnyObjectByType<GeometryManager>();

        if (geometryManager == null)
        {
            Debug.LogWarning("[GeminiConnection] GeometryManager not found in scene. Creating one dynamically.");
            GameObject geoObj = new GameObject("GeometryManager_Dynamic");
            geometryManager = geoObj.AddComponent<GeometryManager>();
        }

        bool suppressSpatialOperation = ShouldSuppressSpatialOperation(commandJson, symbolicAnalysis);
        geometryManager.ProcessCommandJson(commandJson, symbolicAnalysis);

        // Show the Turkish mentor feedback (the text before the JSON block) in the Bilgi panel.
        string feedback = ExtractFeedbackMessage(commandJson);
        if (!string.IsNullOrEmpty(feedback) && feedbackText != null)
            feedbackText.text = feedback;

        // ── LLM Spatial Operation Callback (SpatialFormPipeline dispatch) ──────
        // If the LLM appended a ```spatialop block, route it to SpatialFormPipeline.
        // This powers the AI-driven physics simulation pipeline.
        if (!suppressSpatialOperation)
            LLMCallbackRouter.TryDispatch(commandJson);
        else
            Debug.Log("[GeminiConnection] Ignored spatialop fragmentation because the prompt was detected as a binary split request.");

        ShowStatus("");
    }

    private bool TryHandleLocalSpatialCommand(string normalizedPrompt, SymbolicAnalysisResult symbolicAnalysis)
    {
        string key = TextNormalizer.NormalizeKey(normalizedPrompt);

        if (symbolicAnalysis != null && symbolicAnalysis.RequestsBinaryPartition)
        {
            GeometryManager manager = EnsureGeometryManager();
            bool shouldCreateSplitShape = manager.GetGeneratedObjectCount() == 0 || IsCreateLikeCommand(key);

            if (shouldCreateSplitShape)
                manager.CreateSplitPrimitive(InferLocalShape(key), InferLocalColor(key), symbolicAnalysis.PreferredPartitionAxis, InferLocalScaleVector(key));
            else
                manager.SplitLastGeneratedObject(symbolicAnalysis.PreferredPartitionAxis);

            ShowStatus("Bölünme uygulandı.", StatusType.Info);
            return true;
        }

        if (TryReadRequestedPrimitiveCount(key, out int requestedCount) && IsLocalPrimitiveCountCommand(key))
        {
            EnsureGeometryManager().CreatePrimitiveBatch(InferLocalShape(key), InferLocalColor(key), requestedCount, InferLocalScaleVector(key));
            ShowStatus($"{requestedCount} nesne oluşturuldu.", StatusType.Info);
            return true;
        }

        if (IsLocalFragmentationCommand(key))
        {
            GeometryManager manager = EnsureGeometryManager();
            if (manager.GetGeneratedObjectCount() <= 0)
                return false;

            EnsureSpatialFormPipeline().FragmentAllGeneratedObjects();
            ShowStatus("Parçalanma uygulandı.", StatusType.Info);
            return true;
        }

        if (TryGetLocalBooleanOperation(key, symbolicAnalysis, out string booleanOperation))
        {
            GeometryManager manager = EnsureGeometryManager();
            if (manager.GetGeneratedObjectCount() < 2)
                return false;

            bool applied = manager.ExecuteSceneBooleanOperation(booleanOperation);
            ShowStatus(applied ? $"{booleanOperation} uygulandi." : $"{booleanOperation} uygulanamadi.",
                applied ? StatusType.Info : StatusType.Warning);
            return true;
        }

        return false;
    }

    private bool TryHandleDemoFallbackCommand(string normalizedPrompt, SymbolicAnalysisResult symbolicAnalysis)
    {
        string key = TextNormalizer.NormalizeKey(normalizedPrompt);

        if (IsOpenSandboxCommand(key))
        {
            ShowStatus("Sandbox scene opening.", StatusType.Info);
            SceneManager.LoadScene("Sandbox_Scene");
            return true;
        }

        if (IsStartShowcaseCommand(key))
        {
            ShowStatus("Showcase scene opening.", StatusType.Info);
            SceneManager.LoadScene("Showcase_Scene");
            return true;
        }

        if (IsDemoCubeCompositionCommand(key))
        {
            const string demoJson =
                "HoloLens demo fallback: linear organization with touching cube and cuboid volumes. The contrast in scale makes proportion, rhythm, and balance visible.\n" +
                "```json\n" +
                "[\n" +
                "  { \"action\": \"create\", \"shape\": \"cube\", \"subdivision\": 1, \"color\": \"red\", \"position\": [-0.65, 0, 0], \"scale\": [0.5, 0.5, 0.5], \"rotation\": [0, 0, 0], \"formInteraction\": \"touching\", \"organizationSchema\": \"linear\", \"designPrinciple\": \"balance\", \"subPrinciple\": \"rhythm\" },\n" +
                "  { \"action\": \"create\", \"shape\": \"cube\", \"subdivision\": 1, \"color\": \"blue\", \"position\": [0, 0, 0], \"scale\": [0.8, 0.35, 0.5], \"rotation\": [0, 0, 0], \"formInteraction\": \"touching\", \"organizationSchema\": \"linear\", \"designPrinciple\": \"proportion\", \"subPrinciple\": \"ratio\" },\n" +
                "  { \"action\": \"create\", \"shape\": \"cube\", \"subdivision\": 1, \"color\": \"yellow\", \"position\": [0.65, 0, 0], \"scale\": [0.5, 0.5, 0.5], \"rotation\": [0, 0, 0], \"formInteraction\": \"touching\", \"organizationSchema\": \"linear\", \"designPrinciple\": \"harmony\", \"subPrinciple\": \"repetition\" }\n" +
                "]\n" +
                "```";

            ApplyGeometryCommand(demoJson, symbolicAnalysis);
            if (feedbackText != null)
                feedbackText.text = "LLM endpoint unavailable: using local fallback commands. Demo cube composition created.";

            ShowStatus("Demo cube composition created.", StatusType.Info);
            return true;
        }

        return false;
    }

    private GeometryManager EnsureGeometryManager()
    {
        if (geometryManager != null)
            return geometryManager;

        geometryManager = FindAnyObjectByType<GeometryManager>();
        if (geometryManager != null)
            return geometryManager;

        Debug.LogWarning("[GeminiConnection] GeometryManager not found in scene. Creating one dynamically.");
        GameObject geoObj = new GameObject("GeometryManager_Dynamic");
        geometryManager = geoObj.AddComponent<GeometryManager>();
        return geometryManager;
    }

    private static SpatialFormPipeline EnsureSpatialFormPipeline()
    {
        if (SpatialFormPipeline.Instance != null)
            return SpatialFormPipeline.Instance;

        GameObject pipelineObj = new GameObject("SpatialFormPipeline");
        return pipelineObj.AddComponent<SpatialFormPipeline>();
    }

    private static bool IsLocalFragmentationCommand(string key)
    {
        return key.Contains("parcalanma")
            || key.Contains("parcala")
            || key.Contains("fragment")
            || key.Contains("shatter")
            || key.Contains("explode")
            || key.Contains("dagit")
            || key.Contains("patlat");
    }

    private static bool IsLocalSpatialCommandCandidate(string key, SymbolicAnalysisResult symbolicAnalysis)
    {
        return (symbolicAnalysis != null && symbolicAnalysis.RequestsBinaryPartition)
            || (TryReadRequestedPrimitiveCount(key, out _) && IsLocalPrimitiveCountCommand(key))
            || IsLocalFragmentationCommand(key)
            || TryGetLocalBooleanOperation(key, symbolicAnalysis, out _);
    }

    private static bool TryGetLocalBooleanOperation(string key, SymbolicAnalysisResult symbolicAnalysis, out string operation)
    {
        operation = string.Empty;
        string interaction = symbolicAnalysis != null ? symbolicAnalysis.DetectedFormInteraction : string.Empty;

        if (interaction == "union" ||
            key.Contains("birles") ||
            key.Contains("birlestir") ||
            key.Contains("birlestirme") ||
            key.Contains("birlesme") ||
            key.Contains("combine") ||
            key.Contains("join") ||
            key.Contains("merge") ||
            key.Contains("union"))
        {
            operation = "union";
            return true;
        }

        if (interaction == "intersection" ||
            key.Contains("kesisim") ||
            key.Contains("kesisme") ||
            key.Contains("kesisitir") ||
            key.Contains("kesistir") ||
            key.Contains("kesis") ||
            key.Contains("intersect") ||
            key.Contains("intersection") ||
            key.Contains("ortakhacim"))
        {
            operation = "intersection";
            return true;
        }

        if (interaction == "subtraction" ||
            key.Contains("cikar") ||
            key.Contains("cikarma") ||
            key.Contains("eksilt") ||
            key.Contains("eksilme") ||
            key.Contains("difference") ||
            key.Contains("subtract") ||
            key.Contains("subtraction"))
        {
            operation = "subtraction";
            return true;
        }

        return false;
    }

    private static bool IsDemoCubeCompositionCommand(string key)
    {
        return key.Contains("createdemocubecomposition")
            || key.Contains("democubecomposition")
            || key.Contains("demokupkompozisyonu")
            || key.Contains("demokompozisyon")
            || (key.Contains("demo") && (key.Contains("cube") || key.Contains("kup") || key.Contains("kompozisyon") || key.Contains("composition")));
    }

    private static bool IsStartShowcaseCommand(string key)
    {
        return key.Contains("startshowcase")
            || key.Contains("startexhibition")
            || key.Contains("showcasescene")
            || key.Contains("sergiyibaslat")
            || key.Contains("sergibaslat")
            || key.Contains("showcaseac")
            || key.Contains("showcaseopen");
    }

    private static bool IsOpenSandboxCommand(string key)
    {
        return key.Contains("opensandbox")
            || key.Contains("sandboxmodu")
            || key.Contains("sandboxscene")
            || key.Contains("sandboxac")
            || key.Contains("sandboxopen");
    }

    private static string InferLocalShape(string key)
    {
        if (key.Contains("sphere") || key.Contains("kure") || key.Contains("ball"))
            return "sphere";

        if (key.Contains("triangle") || key.Contains("ucgen") || key.Contains("prism"))
            return "triangularPrism";

        if (key.Contains("cylinder") || key.Contains("silindir") || key.Contains("circle") || key.Contains("daire"))
            return "cylinder";

        return "cube";
    }

    private static Vector3 InferLocalScaleVector(string key)
    {
        if (key.Contains("dikdortgen") || key.Contains("rectangle"))
            return new Vector3(1.6f, 0.8f, 0.35f);

        if (key.Contains("daire") || key.Contains("circle") || key.Contains("disc") || key.Contains("disk"))
            return new Vector3(1f, 0.25f, 1f);

        if (key.Contains("ucgen") || key.Contains("triangle") || key.Contains("prism"))
            return new Vector3(1f, 1f, 0.35f);

        return Vector3.one;
    }

    private static bool IsCreateLikeCommand(string key)
    {
        return key.Contains("olustur")
            || key.Contains("yarat")
            || key.Contains("yap")
            || key.Contains("ekle")
            || key.Contains("create")
            || key.Contains("build")
            || key.Contains("make")
            || key.Contains("spawn");
    }

    private static bool IsLocalPrimitiveCountCommand(string key)
    {
        return key.Contains("tane")
            || key.Contains("adet")
            || key.Contains("kup")
            || key.Contains("kare")
            || key.Contains("dikdortgen")
            || key.Contains("cube")
            || key.Contains("kure")
            || key.Contains("sphere")
            || key.Contains("silindir")
            || key.Contains("cylinder")
            || key.Contains("daire")
            || key.Contains("circle")
            || key.Contains("ucgen")
            || key.Contains("triangle")
            || key.Contains("prism");
    }

    private static bool TryReadRequestedPrimitiveCount(string key, out int count)
    {
        count = 0;
        if (string.IsNullOrWhiteSpace(key))
            return false;

        Match digit = Regex.Match(key, @"(?<!\d)(10|[2-9])(?!\d)");
        if (digit.Success && int.TryParse(digit.Value, out count))
            return true;

        if (key.Contains("ikitane") || key.Contains("ikiadet") || key.Contains("ikikup") || key.Contains("ikicube") ||
            key.Contains("ikikare") || key.Contains("ikiucgen") || key.Contains("ikitriangle") || key.Contains("ikidaire") ||
            key.Contains("twocube") || key.Contains("twocubes") || key.Contains("twosphere") || key.Contains("twospheres") ||
            key.Contains("twocylinder") || key.Contains("twocylinders") || key.Contains("twotriangle") ||
            key.Contains("twotriangles") || key.Contains("twoprism") || key.Contains("twoprisms") ||
            key.Contains("twotriangularprism") || key.Contains("twotriangularprisms"))
        {
            count = 2;
            return true;
        }

        if (key.Contains("uctane") || key.Contains("ucadet") || key.Contains("uckup") || key.Contains("uccube") ||
            key.Contains("uckare") || key.Contains("ucucgen") || key.Contains("uctriangle") || key.Contains("ucdaire") ||
            key.Contains("threecube") || key.Contains("threecubes") || key.Contains("threesphere") ||
            key.Contains("threespheres") || key.Contains("threecylinder") || key.Contains("threecylinders") ||
            key.Contains("threeprism") || key.Contains("threeprisms") || key.Contains("threetriangularprism"))
        {
            count = 3;
            return true;
        }

        if (key.Contains("dorttane") || key.Contains("dortadet") || key.Contains("dortkup") || key.Contains("dortcube") ||
            key.Contains("dortkare") || key.Contains("dortucgen") || key.Contains("dorttriangle") || key.Contains("dortdaire"))
        {
            count = 4;
            return true;
        }

        if (key.Contains("bestane") || key.Contains("besadet") || key.Contains("beskup") || key.Contains("bescube") ||
            key.Contains("beskare") || key.Contains("besucgen") || key.Contains("bestriangle") || key.Contains("besdaire"))
        {
            count = 5;
            return true;
        }

        return false;
    }

    private static string InferLocalColor(string key)
    {
        if (key.Contains("kirmizi") || key.Contains("red")) return "red";
        if (key.Contains("mavi") || key.Contains("blue")) return "blue";
        if (key.Contains("sari") || key.Contains("yellow")) return "yellow";
        if (key.Contains("yesil") || key.Contains("green")) return "green";
        if (key.Contains("siyah") || key.Contains("black")) return "black";
        if (key.Contains("turuncu") || key.Contains("orange")) return "orange";
        if (key.Contains("mor") || key.Contains("purple")) return "purple";
        if (key.Contains("pembe") || key.Contains("pink")) return "pink";
        if (key.Contains("gri") || key.Contains("gray") || key.Contains("grey")) return "gray";
        if (key.Contains("kahverengi") || key.Contains("brown")) return "brown";
        if (key.Contains("cyan")) return "cyan";
        return "white";
    }

    private static bool ShouldSuppressSpatialOperation(string response, SymbolicAnalysisResult symbolicAnalysis)
    {
        if (symbolicAnalysis == null || !symbolicAnalysis.RequestsBinaryPartition)
            return false;

        if (string.IsNullOrWhiteSpace(response))
            return false;

        return response.IndexOf("```spatialop", StringComparison.OrdinalIgnoreCase) >= 0 &&
               response.IndexOf("fragmentation", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>
    /// Extracts the mentor's Turkish explanation from the full AI response.
    /// The response format is: [Turkish text] followed by ```json ... ``.
    /// We display the Turkish text and hide the raw JSON from the user.
    /// </summary>
    private string ExtractFeedbackMessage(string fullResponse)
    {
        if (string.IsNullOrEmpty(fullResponse)) return null;

        // Find the start of the JSON block
        int jsonFence = fullResponse.IndexOf("```json", StringComparison.OrdinalIgnoreCase);
        if (jsonFence < 0) jsonFence = fullResponse.IndexOf("```",  StringComparison.OrdinalIgnoreCase);
        if (jsonFence < 0) jsonFence = fullResponse.IndexOf('[');  // bare JSON array
        if (jsonFence < 0) jsonFence = fullResponse.IndexOf('{');  // bare JSON object

        string text = jsonFence > 0
            ? fullResponse.Substring(0, jsonFence).Trim()
            : fullResponse.Trim();

        // Strip markdown bold/italic markers
        text = Regex.Replace(text, @"\*{1,2}(.+?)\*{1,2}", "$1");
        text = Regex.Replace(text, @"#{1,3}\s*", "");

        return text.Length > 15 ? text : null;
    }

    /// <summary>
    /// Builds the final prompt by prepending the current scene state (so the AI sees
    /// where existing objects are) and appending local keyword hints from the analyzer.
    /// </summary>
    private string BuildPromptWithLocalHints(string normalizedPrompt, SymbolicAnalysisResult symbolicAnalysis)
    {
        StringBuilder builder = new StringBuilder(1024);

        // ── Inject current scene so the AI can position new objects correctly ──
        string sceneJson = geometryManager != null ? geometryManager.GetSceneHistoryAsJson() : string.Empty;
        if (!string.IsNullOrEmpty(sceneJson))
        {
            builder.AppendLine("[SCENE STATE — objects already in the scene (do NOT recreate these):");
            builder.AppendLine(sceneJson);
            builder.AppendLine("]");
            builder.AppendLine();
        }

        builder.AppendLine(normalizedPrompt);

        if (symbolicAnalysis == null)
            return builder.ToString();

        // ── Append local keyword hints ─────────────────────────────────────────
        bool hasAnyHint =
            symbolicAnalysis.RequestsBinaryPartition ||
            !string.IsNullOrEmpty(symbolicAnalysis.DetectedFormInteraction) ||
            !string.IsNullOrEmpty(symbolicAnalysis.DetectedDesignPrinciple) ||
            !string.IsNullOrEmpty(symbolicAnalysis.DetectedSubPrinciple) ||
            !string.IsNullOrEmpty(symbolicAnalysis.DetectedOrganizationSchema);

        if (!hasAnyHint)
            return builder.ToString();

        builder.AppendLine();
        builder.Append("[Local hints from student input:");

        if (symbolicAnalysis.RequestsBinaryPartition)
        {
            builder.Append(" binaryPartition=true;");
            builder.Append(" preferredAxis=");
            builder.Append(symbolicAnalysis.PreferredPartitionAxis.ToString().ToLowerInvariant());
            builder.Append(";");
        }

        if (!string.IsNullOrEmpty(symbolicAnalysis.DetectedFormInteraction))
        {
            builder.Append(" formInteraction=");
            builder.Append(symbolicAnalysis.DetectedFormInteraction);
            builder.Append(";");
        }

        if (!string.IsNullOrEmpty(symbolicAnalysis.DetectedDesignPrinciple))
        {
            builder.Append(" designPrinciple=");
            builder.Append(symbolicAnalysis.DetectedDesignPrinciple);
            builder.Append(";");
        }

        if (!string.IsNullOrEmpty(symbolicAnalysis.DetectedSubPrinciple))
        {
            builder.Append(" subPrinciple=");
            builder.Append(symbolicAnalysis.DetectedSubPrinciple);
            builder.Append(";");
        }

        if (!string.IsNullOrEmpty(symbolicAnalysis.DetectedOrganizationSchema))
        {
            builder.Append(" organizationSchema=");
            builder.Append(symbolicAnalysis.DetectedOrganizationSchema);
            builder.Append(";");
        }

        builder.AppendLine(" — please honour these in your JSON and Turkish explanation.]");

        return builder.ToString();
    }

    /// <summary>
    /// Returns true when the user explicitly wants to clear the scene.
    /// These commands are handled locally without an AI call.
    /// </summary>
    private bool IsResetCommand(string normalizedPrompt)
    {
        if (string.IsNullOrWhiteSpace(normalizedPrompt))
            return false;

        string lower = normalizedPrompt.ToLowerInvariant().Trim();
        return lower.Contains("temizle") ||
               lower.Contains("sifirla") ||
               lower.Contains("sifirla") ||
               lower.Contains("resetle") ||
               lower.Contains("sahneyi sil") ||
               lower.Contains("yeniden basla") ||
               lower == "reset" ||
               lower == "clear";
    }

    /// <summary>
    /// Lightweight NLP to detect Abstract City intent.
    /// Looks for (city/kent/şehir) + (yap/kur/göster/model)
    /// </summary>
    private bool IsAbstractCityCommand(string normalizedPrompt)
    {
        if (string.IsNullOrWhiteSpace(normalizedPrompt)) return false;
        string lower = normalizedPrompt.ToLowerInvariant().Trim();
        
        bool hasCity = lower.Contains("şehir") || lower.Contains("sehir") || lower.Contains("kent") || lower.Contains("city");
        bool hasAction = lower.Contains("kur") || lower.Contains("yap") || lower.Contains("göster") || lower.Contains("model") || lower.Contains("oluştur");
        
        return (hasCity && hasAction) || lower.Contains("abstract city") || lower.Contains("soyut şehir");
    }

    /// <summary>
    /// Lightweight NLP to detect Radial Monument intent.
    /// Looks for (ışınsal/radyal/merkez) + (denge/anıt/göster)
    /// </summary>
    private bool IsRadialMonumentCommand(string normalizedPrompt)
    {
        if (string.IsNullOrWhiteSpace(normalizedPrompt)) return false;
        string lower = normalizedPrompt.ToLowerInvariant().Trim();
        
        bool hasRadial = lower.Contains("ışınsal") || lower.Contains("isinsal") || lower.Contains("radyal") || lower.Contains("radial");
        bool hasTarget = lower.Contains("denge") || lower.Contains("anıt") || lower.Contains("göster") || lower.Contains("model");
        
        return (hasRadial && hasTarget) || lower.Contains("radial balance");
    }

    /// <summary>
    /// Lightweight NLP to detect Deconstruction intent.
    /// Looks for (parça/erozyon/dağıl/kopma) + (anıt/göster/yap/model)
    /// </summary>
    private bool IsDeconstructionCommand(string normalizedPrompt)
    {
        if (string.IsNullOrWhiteSpace(normalizedPrompt)) return false;
        string lower = normalizedPrompt.ToLowerInvariant().Trim();
        
        bool hasDecon = lower.Contains("parçalan") || lower.Contains("parcalan") || lower.Contains("erozyon") || lower.Contains("dağılan") || lower.Contains("deconstruction");
        bool hasTarget = lower.Contains("anıt") || lower.Contains("göster") || lower.Contains("yap") || lower.Contains("model");
        
        return (hasDecon && hasTarget) || lower.Contains("sürekli parçalanma") || lower.Contains("surekli parcalanma");
    }

    /// <summary>
    /// Lightweight NLP to detect Exhibition Loop intent.
    /// Looks for (sergi/loop/sunum) + (başlat/baslat/göster)
    /// </summary>
    private bool IsExhibitionCommand(string normalizedPrompt)
    {
        if (string.IsNullOrWhiteSpace(normalizedPrompt)) return false;
        string lower = normalizedPrompt.ToLowerInvariant().Trim();
        
        bool hasExhibition = lower.Contains("sergi") || lower.Contains("loop") || lower.Contains("sunum") || lower.Contains("exhibition");
        bool hasAction = lower.Contains("başlat") || lower.Contains("baslat") || lower.Contains("göster") || lower.Contains("otomatik");
        
        return (hasExhibition && hasAction) || lower.Contains("start exhibition") || lower.Contains("showcase loop");
    }


    /// <summary>
    /// Sends one request to the OpenAI-compatible local endpoint and returns only the model's JSON text.
    /// Handles one optional retry for temporary HTTP failures.
    /// </summary>
    private async Task<string> SendPromptToGeminiAsync(
        string userPrompt,
        string resolvedApiKey,
        CancellationToken cancellationToken,
        int retryAttempt = 0)
    {
        string requestUrl = ResolveLocalAiUrl();
        if (HoloLensBuildGuard.ShouldSkipLocalhostLlmOnDevice(requestUrl))
        {
            Debug.LogWarning($"[GeminiConnection] Skipping localhost LLM endpoint on device build: {requestUrl}");
            ShowStatus(HoloLensBuildGuard.LlmUnavailableStatus, StatusType.Warning);
            return null;
        }

        string requestJson = JsonConvert.SerializeObject(BuildRequestBody(userPrompt));
        byte[] requestBytes = Encoding.UTF8.GetBytes(requestJson);

        using (UnityWebRequest request = new UnityWebRequest(requestUrl, UnityWebRequest.kHttpVerbPOST))
        {
            request.uploadHandler = new UploadHandlerRaw(requestBytes);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + resolvedApiKey);

            UnityWebRequestAsyncOperation operation = request.SendWebRequest();
            while (!operation.isDone)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
            }

            if (request.result == UnityWebRequest.Result.Success)
                return ExtractCommandJson(request.downloadHandler.text);

            if (request.responseCode == 429)
                return await HandleRateLimitAsync(request, userPrompt, resolvedApiKey, cancellationToken, retryAttempt);

            if (request.responseCode == 503)
                return await HandleServiceUnavailableAsync(request, userPrompt, resolvedApiKey, cancellationToken, retryAttempt);

            HandleHttpError(request);
            return null;
        }
    }

    /// <summary>
    /// Builds the OpenAI-compatible request body.
    /// </summary>
    private object BuildRequestBody(string userPrompt)
    {
        return new
        {
            model = ResolveLocalModel(),
            messages = new[]
            {
                new { role = "system", content = SystemInstruction },
                new { role = "user", content = userPrompt }
            },
            temperature = Mathf.Clamp01(localTemperature),
            // Complex structures like doghouses need more room than the default chat response.
            max_tokens = Mathf.Clamp(localMaxOutputTokens, 256, 8192)
        };
    }

    /// <summary>
    /// Waits for the server or inspector retry delay, then retries the request once.
    /// </summary>
    private async Task<string> HandleRateLimitAsync(
        UnityWebRequest request,
        string userPrompt,
        string resolvedApiKey,
        CancellationToken cancellationToken,
        int retryAttempt)
    {
        Debug.LogError($"[GeminiConnection] HTTP 429 rate limit: {request.error}");

        float retryDelaySeconds = GetRetryDelaySeconds(request);
        if (retryDelaySeconds <= 0f || retryAttempt >= MaxAutomaticRetryAttempts)
        {
            ShowStatus("API kotası doldu (429). Birkaç saniye bekleyip tekrar deneyin.", StatusType.Error);
            return null;
        }

        await WaitForRateLimitRetryAsync(retryDelaySeconds, cancellationToken);
        lastRequestTime = -999f;

        return await SendPromptToGeminiAsync(userPrompt, resolvedApiKey, cancellationToken, retryAttempt + 1);
    }

    /// <summary>
    /// Retries once when API reports temporary service unavailability.
    /// </summary>
    private async Task<string> HandleServiceUnavailableAsync(
        UnityWebRequest request,
        string userPrompt,
        string resolvedApiKey,
        CancellationToken cancellationToken,
        int retryAttempt)
    {
        Debug.LogWarning($"[GeminiConnection] Local LLM HTTP 503 service unavailable: {request.error}");

        if (retryAttempt >= MaxAutomaticRetryAttempts)
        {
            HandleHttpError(request);
            return null;
        }

        float retryDelaySeconds = Mathf.Max(ServiceUnavailableRetryDelaySeconds, GetRetryDelaySeconds(request));
        ShowStatus($"Sunucu meşgul. {retryDelaySeconds:F0}s sonra tekrar deneniyor...", StatusType.Warning);

        await Task.Delay(TimeSpan.FromSeconds(retryDelaySeconds), cancellationToken);
        lastRequestTime = -999f;

        return await SendPromptToGeminiAsync(userPrompt, resolvedApiKey, cancellationToken, retryAttempt + 1);
    }

    /// <summary>
    /// Chooses the larger value between Retry-After and the inspector retry delay.
    /// </summary>
    private float GetRetryDelaySeconds(UnityWebRequest request)
    {
        float retryDelaySeconds = automaticRetryDelaySeconds;
        string retryAfterHeader = request.GetResponseHeader("Retry-After");

        if (float.TryParse(retryAfterHeader, out float serverDelaySeconds))
            retryDelaySeconds = Mathf.Max(retryDelaySeconds, serverDelaySeconds);

        return retryDelaySeconds;
    }

    /// <summary>
    /// Shows a visible countdown while waiting before an automatic retry.
    /// </summary>
    private async Task WaitForRateLimitRetryAsync(float delaySeconds, CancellationToken cancellationToken)
    {
        Debug.LogWarning($"[GeminiConnection] Retrying after {delaySeconds:F0}s due to rate limit.");

        float remainingSeconds = delaySeconds;
        while (remainingSeconds > 0f)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ShowStatus($"API kotası doldu. {remainingSeconds:F0}s sonra tekrar deneniyor...", StatusType.Warning);

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            remainingSeconds -= 1f;
        }

        ShowStatus("Tekrar deneniyor...", StatusType.Info);
    }

    /// <summary>
    /// Extracts the model text from the OpenAI-compatible response envelope.
    /// </summary>
    private string ExtractCommandJson(string rawResponse)
    {
        try
        {
            JObject response = JObject.Parse(rawResponse);
            JToken message = response["choices"]?[0]?["message"];

            // Primary: standard content field.
            string commandText = message?["content"]?.ToString();

            // Fallback: thinking/reasoning models (e.g. Gemma 4, DeepSeek-R1) may return
            // an empty 'content' and put their full output inside 'reasoning_content'.
            if (string.IsNullOrWhiteSpace(commandText))
            {
                commandText = message?["reasoning_content"]?.ToString();
                if (!string.IsNullOrWhiteSpace(commandText))
                    Debug.LogWarning("[GeminiConnection] 'content' was empty — falling back to 'reasoning_content'.");
            }

            if (string.IsNullOrWhiteSpace(commandText))
            {
                Debug.LogError($"[GeminiConnection] Response did not contain command text.\nRaw response: {rawResponse}");
                ShowStatus("Model boş yanıt döndürdü.", StatusType.Error);
                return null;
            }

            return commandText;
        }
        catch (Exception exception)
        {
            Debug.LogError($"[GeminiConnection] Response parse failed: {exception.Message}\nRaw response: {rawResponse}");
            ShowStatus("Yanıt çözümlenemedi.", StatusType.Error);
            return null;
        }
    }

    /// <summary>
    /// Converts non-429 HTTP failures into user-facing status messages.
    /// </summary>
    private void HandleHttpError(UnityWebRequest request)
    {
        Debug.LogError($"[GeminiConnection] Local LLM HTTP error {request.responseCode}: {request.error}\n{request.downloadHandler?.text}");

        if (request.result == UnityWebRequest.Result.ConnectionError || request.responseCode == 0)
        {
            ShowStatus(HoloLensBuildGuard.LlmUnavailableStatus, StatusType.Warning);
            return;
        }

        string errorMessage = request.responseCode switch
        {
            400 => "Geçersiz istek (HTTP 400). Komut formatını kontrol edin.",
            401 => "API anahtarı geçersiz (HTTP 401). Yerel endpoint ayarını veya anahtarı kontrol edin.",
            403 => "API anahtarı yetkisiz (HTTP 403).",
            500 => "Yerel LLM sunucu hatası (HTTP 500). Tekrar deneyin.",
            503 => "Yerel LLM şu an meşgul (HTTP 503). Bir süre bekleyin.",
            _ => $"Bağlantı hatası ({request.responseCode}): {request.error}"
        };

        ShowStatus(errorMessage, StatusType.Error);
    }

    /// <summary>
    /// Enforces local cooldown before starting a new request.
    /// </summary>
    private bool CanStartRequest()
    {
        float elapsedSeconds = Time.realtimeSinceStartup - lastRequestTime;
        if (elapsedSeconds >= minSecondsBetweenRequests)
            return true;

        float remainingSeconds = minSecondsBetweenRequests - elapsedSeconds;
        ShowStatus($"Lütfen {remainingSeconds:F1}s bekleyin...", StatusType.Warning);
        Debug.LogWarning($"[GeminiConnection] Cooldown active. {remainingSeconds:F1}s remaining.");
        return false;
    }

    /// <summary>
    /// Returns an inspector/environment key when provided, otherwise a dummy key for local LM Studio.
    /// </summary>
    private string ResolveApiKey()
    {
        if (!string.IsNullOrWhiteSpace(apiKey))
            return apiKey.Trim();

        string localKey = Environment.GetEnvironmentVariable(LocalApiKeyEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(localKey))
            return localKey.Trim();

        string geminiKey = Environment.GetEnvironmentVariable(ApiKeyEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(geminiKey))
            return geminiKey.Trim();

        // Local LM Studio doesn't require an actual API key.
        return "lm-studio-local-key";
    }

    private string ResolveLocalAiUrl()
    {
        return string.IsNullOrWhiteSpace(localAiUrl)
            ? DefaultLocalAiUrl
            : localAiUrl.Trim();
    }

    private string ResolveLocalModel()
    {
        return string.IsNullOrWhiteSpace(localModel)
            ? "local-model"
            : localModel.Trim();
    }

    /// <summary>
    /// Repairs common speech or typing mistakes before the prompt reaches Gemini.
    /// </summary>
    private string NormalizeUserPrompt(string userPrompt)
    {
        if (string.IsNullOrWhiteSpace(userPrompt))
            return userPrompt;

        return Regex.Replace(userPrompt, @"\bavi\b", "mavi", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    /// <summary>
    /// Disables inputs and shows the loading state.
    /// </summary>
    private void BeginLoadingState()
    {
        isRequestInProgress = true;

        if (sendButton != null)
            sendButton.interactable = false;

        if (userInputField != null)
            userInputField.interactable = false;

        ShowStatus("Düşünüyor...", StatusType.Info);
    }

    /// <summary>
    /// Restores inputs and optionally shows the remaining cooldown.
    /// </summary>
    private void EndLoadingState()
    {
        isRequestInProgress = false;

        if (sendButton != null)
            sendButton.interactable = true;

        if (userInputField != null)
            userInputField.interactable = true;

        float elapsedSeconds = Time.realtimeSinceStartup - lastRequestTime;
        float remainingCooldownSeconds = minSecondsBetweenRequests - elapsedSeconds;
        if (remainingCooldownSeconds > 0.5f)
            ShowStatus($"Sonraki komut için {remainingCooldownSeconds:F0}s bekleyin.", StatusType.Warning);
    }

    private enum StatusType
    {
        Info,
        Warning,
        Error
    }

    /// <summary>
    /// Updates the status text and color in one place.
    /// </summary>
    private void ShowStatus(string message, StatusType statusType = StatusType.Info)
    {
        if (statusMessageText == null)
            return;

        statusMessageText.text = message;
        statusMessageText.color = statusType switch
        {
            StatusType.Error => new Color(0.9f, 0.2f, 0.2f),
            StatusType.Warning => new Color(1.0f, 0.7f, 0.0f),
            _ => Color.white
        };
    }
}
