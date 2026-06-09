using UnityEngine;

namespace Showcase
{
    public static class RealisticMaterialGenerator
    {
        public static Material GenerateBaseMaterial()
        {
            Material mat = HoloLensSafeMaterialUtility.CreateMaterial(new Color(0.92f, 0.90f, 0.88f), "RealisticMaterialGenerator base", false, false);
            if (mat == null)
                return null;

            // Light architectural concrete/stone: soft warm white
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", 0.1f); // Matte finish
            return mat;
        }

        public static Material[] GenerateAccentMaterials()
        {
            // Soft Terracotta
            Material terracotta = CreateAccent(new Color(0.80f, 0.45f, 0.35f), "RealisticMaterialGenerator terracotta");

            // Ocean Blue
            Material oceanBlue = CreateAccent(new Color(0.35f, 0.60f, 0.75f), "RealisticMaterialGenerator ocean blue");

            // Sunlight Yellow
            Material sunlightYellow = CreateAccent(new Color(0.95f, 0.85f, 0.40f), "RealisticMaterialGenerator sunlight yellow");

            return new Material[] { terracotta, oceanBlue, sunlightYellow };
        }

        private static Material CreateAccent(Color color, string context)
        {
            Material material = HoloLensSafeMaterialUtility.CreateMaterial(color, context, false, false);
            if (material != null && material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", 0.1f);

            return material;
        }
    }
}
