using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace HoloLensApp.StableDemo
{
    [DisallowMultipleComponent]
    public sealed class StableDemoObject : MonoBehaviour
    {
        [SerializeField] private int stableId;
        [SerializeField] private StableDemoShape shape;
        [SerializeField] private string formInteraction;
        [SerializeField] private string organizationSchema;
        [SerializeField] private string designPrinciple;
        [SerializeField] private string subPrinciple;

        private Renderer[] renderers;
        private Color[] originalColors;
        private MaterialPropertyBlock propertyBlock;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public int StableId => stableId;
        public StableDemoShape Shape => shape;
        public XRGrabInteractable GrabInteractable { get; private set; }
        public Rigidbody Body { get; private set; }

        public void Initialize(int id, StableGeometryCommand command)
        {
            stableId = id;
            shape = command != null ? command.Shape : StableDemoShape.Cube;
            formInteraction = command?.FormInteraction ?? string.Empty;
            organizationSchema = command?.OrganizationSchema ?? string.Empty;
            designPrinciple = command?.DesignPrinciple ?? string.Empty;
            subPrinciple = command?.SubPrinciple ?? string.Empty;

            Body = GetComponent<Rigidbody>();
            GrabInteractable = GetComponent<XRGrabInteractable>();
            renderers = GetComponentsInChildren<Renderer>(includeInactive: true);
            originalColors = new Color[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                Material material = renderers[i] != null ? renderers[i].sharedMaterial : null;
                originalColors[i] = GetMaterialColor(material);
            }
        }

        public void SetSelectedVisual(bool selected)
        {
            if (renderers == null)
                renderers = GetComponentsInChildren<Renderer>(includeInactive: true);

            if (propertyBlock == null)
                propertyBlock = new MaterialPropertyBlock();

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                    continue;

                Color baseColor = originalColors != null && i < originalColors.Length
                    ? originalColors[i]
                    : GetMaterialColor(renderer.sharedMaterial);
                Color targetColor = selected ? Color.Lerp(baseColor, Color.cyan, 0.45f) : baseColor;
                renderer.GetPropertyBlock(propertyBlock);
                propertyBlock.SetColor(BaseColorId, targetColor);
                propertyBlock.SetColor(ColorId, targetColor);
                renderer.SetPropertyBlock(propertyBlock);
            }
        }

        private static Color GetMaterialColor(Material material)
        {
            if (material == null)
                return Color.white;

            if (material.HasProperty(BaseColorId))
                return material.GetColor(BaseColorId);

            return material.HasProperty(ColorId) ? material.GetColor(ColorId) : Color.white;
        }

        public override string ToString()
        {
            return $"{name}#{stableId}";
        }
    }
}
