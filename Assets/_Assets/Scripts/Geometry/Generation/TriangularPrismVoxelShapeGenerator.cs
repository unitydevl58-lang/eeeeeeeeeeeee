using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Generates an upright triangular prism: triangular X/Y section extruded along Z.
/// </summary>
public sealed class TriangularPrismVoxelShapeGenerator : IVoxelShapeGenerator
{
    public VoxelShape Shape => VoxelShape.TriangularPrism;

    public void FillVoxels(int subdivision, List<Vector3Int> output)
    {
        output.Clear();

        for (int x = 0; x < subdivision; x++)
        for (int y = 0; y < subdivision; y++)
        for (int z = 0; z < subdivision; z++)
        {
            Vector3 normalizedCenter = GetNormalizedVoxelCenter(x, y, z, subdivision);
            float allowedHalfWidth = Mathf.Max(0f, (1f - normalizedCenter.y) * 0.5f);
            if (Mathf.Abs(normalizedCenter.x) <= allowedHalfWidth)
                output.Add(new Vector3Int(x, y, z));
        }
    }

    private Vector3 GetNormalizedVoxelCenter(int x, int y, int z, int subdivision)
    {
        float scale = 2f / subdivision;
        return new Vector3(
            (x + 0.5f) * scale - 1f,
            (y + 0.5f) * scale - 1f,
            (z + 0.5f) * scale - 1f);
    }
}
