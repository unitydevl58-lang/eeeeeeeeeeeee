using UnityEngine;

/// <summary>
/// Small runtime marker for objects produced by the main GeometryManager pipeline.
/// It gives demo controls a stable way to prefer generated forms over incidental scene objects.
/// </summary>
[DisallowMultipleComponent]
public sealed class GeneratedObjectIdentity : MonoBehaviour
{
    private static int fallbackSequenceId = 100000;

    [SerializeField] private int sequenceId;
    [SerializeField] private string sourceShape;

    public int SequenceId => sequenceId;
    public string SourceShape => sourceShape;

    public static int NextFallbackId()
    {
        return fallbackSequenceId++;
    }

    public void Initialize(int id, string shape)
    {
        sequenceId = id;
        sourceShape = string.IsNullOrWhiteSpace(shape) ? "unknown" : shape;
    }
}
