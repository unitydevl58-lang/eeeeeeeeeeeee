using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using HoloLensApp.Interaction.Math;
using HoloLensApp.Interaction.Snapping;
using UnityEngine.XR.Interaction.Toolkit;

namespace HoloLensApp.Interaction.CSG
{
    /// <summary>
    /// Performs runtime mesh booleans and spawns interactable forms.
    /// </summary>
    public class CSGFormManager : MonoBehaviour
    {
        public static CSGFormManager Instance { get; private set; }

        [Header("CSG")]
        [SerializeField] private CSGMaterialLibrary materialLibrary;

        private ICSGProvider _csgProvider;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            _csgProvider = GetComponent<ICSGProvider>();

            if (_csgProvider == null)
                _csgProvider = gameObject.AddComponent<PbCSGProvider>();

            if (materialLibrary == null)
                materialLibrary = CSGMaterialLibrary.Instance ?? FindAnyObjectByType<CSGMaterialLibrary>();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void SetProvider(ICSGProvider provider)
        {
            _csgProvider = provider;
        }

        public async void ProcessCSGOperation(
            GameObject objA,
            GameObject objB,
            CSGOperationType operationType,
            bool destroyOperands = true)
        {
            if (objA == null || objB == null)
            {
                Debug.LogError("[CSGFormManager] Operand objects cannot be null.");
                return;
            }

            if (_csgProvider == null)
            {
                Debug.LogError("[CSGFormManager] No ICSGProvider assigned.");
                return;
            }

            if (!HasMeshInHierarchy(objA) || !HasMeshInHierarchy(objB))
            {
                Debug.LogError("[CSGFormManager] Both operands require at least one MeshFilter + mesh in their hierarchy.");
                return;
            }

            Debug.Log($"[CSGFormManager] Starting {operationType} with '{objA.name}' + '{objB.name}'.");
            List<RigidbodySnapshot> snapshots = FreezeRigidbodies(objA, objB);

            Vector3 spawnPosition = (objA.transform.position + objB.transform.position) * 0.5f;
            WongInteractionState preState = ShapeInteractionManager.EvaluatePairStatic(objA, objB);

            Mesh resultingMesh;
            try
            {
                resultingMesh = await _csgProvider.PerformCSGAsync(objA, objB, operationType);
            }
            catch (System.Exception exception)
            {
                Debug.LogError($"[CSGFormManager] CSG failed during {operationType}: {exception.Message}");
                RestoreRigidbodies(snapshots);
                return;
            }

            if (resultingMesh == null)
            {
                Debug.LogWarning("[CSGFormManager] CSG returned null mesh.");
                RestoreRigidbodies(snapshots);
                return;
            }

            GameObject result = CreatePhysicalForm(resultingMesh, spawnPosition, operationType, preState);

            if (destroyOperands)
            {
                Destroy(objA);
                Destroy(objB);
            }
            else
            {
                RestoreRigidbodies(snapshots);
            }

            GeminiConnection gemini = FindAnyObjectByType<GeminiConnection>();
            gemini?.SendPhysicsResultToLLM(
                $"CSG {operationType} tamamlandı. Wong durumu: {preState}. Sonuç: {result.name}");
        }

        public async void ProcessMultiUnionAsync(System.Collections.Generic.List<GameObject> clusterObjects)
        {
            if (clusterObjects == null || clusterObjects.Count < 2) return;

            if (_csgProvider == null)
            {
                Debug.LogError("[CSGFormManager] No ICSGProvider assigned.");
                return;
            }

            GameObject currentBase = clusterObjects[0];
            Vector3 centerPos = Vector3.zero;

            for (int i = 0; i < clusterObjects.Count; i++)
            {
                centerPos += clusterObjects[i].transform.position;
            }
            centerPos /= clusterObjects.Count;

            for (int i = 1; i < clusterObjects.Count; i++)
            {
                GameObject nextObj = clusterObjects[i];
                Mesh intermediateMesh = await _csgProvider.PerformCSGAsync(currentBase, nextObj, CSGOperationType.Union);
                
                if (intermediateMesh == null)
                {
                    Debug.LogWarning("[CSGFormManager] MultiUnion failed at step " + i);
                    if (currentBase != clusterObjects[0]) Destroy(currentBase);
                    return;
                }

                if (i < clusterObjects.Count - 1)
                {
                    GameObject tempBase = new GameObject("Temp_CSG_Base");
                    tempBase.transform.position = Vector3.zero; 
                    MeshFilter mf = tempBase.AddComponent<MeshFilter>();
                    mf.sharedMesh = intermediateMesh;
                    
                    if (currentBase != clusterObjects[0]) Destroy(currentBase);
                    currentBase = tempBase;
                }
                else
                {
                    GameObject result = CreatePhysicalForm(intermediateMesh, centerPos, CSGOperationType.Union, WongInteractionState.Penetration);
                    
                    if (currentBase != clusterObjects[0]) Destroy(currentBase);

                    foreach (var obj in clusterObjects)
                    {
                        if (obj != null) Destroy(obj);
                    }
                    
                    GeminiConnection gemini = FindAnyObjectByType<GeminiConnection>();
                    gemini?.SendPhysicsResultToLLM($"CSG Cluster Multi-Union tamamlandı. Sonuç: {result.name}");
                }
            }
        }

        private struct RigidbodySnapshot
        {
            public Rigidbody Body;
            public bool WasKinematic;
            public bool UsedGravity;
            public Vector3 LinearVelocity;
            public Vector3 AngularVelocity;
        }

        private static List<RigidbodySnapshot> FreezeRigidbodies(params GameObject[] operands)
        {
            List<RigidbodySnapshot> snapshots = new List<RigidbodySnapshot>();
            if (operands == null)
                return snapshots;

            for (int i = 0; i < operands.Length; i++)
            {
                GameObject operand = operands[i];
                if (operand == null)
                    continue;

                Rigidbody[] bodies = operand.GetComponentsInChildren<Rigidbody>(includeInactive: true);
                for (int j = 0; j < bodies.Length; j++)
                {
                    Rigidbody rb = bodies[j];
                    if (rb == null)
                        continue;

                    snapshots.Add(new RigidbodySnapshot
                    {
                        Body = rb,
                        WasKinematic = rb.isKinematic,
                        UsedGravity = rb.useGravity,
                        LinearVelocity = rb.velocity,
                        AngularVelocity = rb.angularVelocity
                    });

                    rb.velocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    rb.useGravity = false;
                    rb.isKinematic = true;
                }
            }

            return snapshots;
        }

        private static void RestoreRigidbodies(List<RigidbodySnapshot> snapshots)
        {
            if (snapshots == null)
                return;

            for (int i = 0; i < snapshots.Count; i++)
            {
                RigidbodySnapshot snapshot = snapshots[i];
                if (snapshot.Body == null)
                    continue;

                snapshot.Body.isKinematic = snapshot.WasKinematic;
                snapshot.Body.useGravity = snapshot.UsedGravity;
                if (!snapshot.Body.isKinematic)
                {
                    snapshot.Body.velocity = Vector3.zero;
                    snapshot.Body.angularVelocity = Vector3.zero;
                }
            }
        }

        private GameObject CreatePhysicalForm(
            Mesh mesh,
            Vector3 spawnPosition,
            CSGOperationType operationType,
            WongInteractionState wongState)
        {
            GameObject newForm = new GameObject($"CSG_{operationType}_{wongState}");
            newForm.transform.position = spawnPosition;
            GameObject sceneRoot = GameObject.Find("AI_Scene") ?? new GameObject("AI_Scene");
            newForm.transform.SetParent(sceneRoot.transform, worldPositionStays: true);
            GeneratedObjectIdentity identity = newForm.AddComponent<GeneratedObjectIdentity>();
            GeometryManager geometryManager = GeometryManager.Instance ?? FindAnyObjectByType<GeometryManager>();
            int sequenceId = geometryManager != null
                ? geometryManager.AllocateGeneratedSequenceId()
                : GeneratedObjectIdentity.NextFallbackId();
            identity.Initialize(sequenceId, operationType.ToString());

            MeshFilter meshFilter = newForm.AddComponent<MeshFilter>();
            meshFilter.sharedMesh = mesh;

            MeshRenderer renderer = newForm.AddComponent<MeshRenderer>();
            if (materialLibrary != null)
            {
                CSGMaterialProfile profile = materialLibrary.ProfileForOperation(operationType);
                materialLibrary.ApplyProfile(renderer, profile);
            }

            MeshCollider collider = newForm.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = true;

            Rigidbody rb = newForm.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.isKinematic = true;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

            XRGrabInteractable grab = newForm.AddComponent<XRGrabInteractable>();
            grab.movementType = XRBaseInteractable.MovementType.Kinematic;
            grab.throwOnDetach = false;

            GridSnapper grid = newForm.AddComponent<GridSnapper>();
            grid.CellFootprint = Vector3Int.one;

            FormInteractable form = newForm.AddComponent<FormInteractable>();
            ShapeInteractionManager.Instance?.RegisterForm(form);

            return newForm;
        }

        private static bool HasMeshInHierarchy(GameObject obj)
        {
            if (obj == null)
                return false;

            MeshFilter[] filters = obj.GetComponentsInChildren<MeshFilter>(includeInactive: true);
            for (int i = 0; i < filters.Length; i++)
            {
                if (filters[i] != null && filters[i].sharedMesh != null)
                    return true;
            }

            return false;
        }
    }
}
