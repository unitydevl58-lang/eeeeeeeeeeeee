using UnityEngine;

namespace HoloLensApp.StableDemo
{
    public enum StableDemoAction
    {
        Create,
        Union,
        Intersection,
        Subtraction,
        Reset,
        Select
    }

    public enum StableDemoShape
    {
        Cube,
        Cylinder,
        Sphere,
        TriangularPrism
    }

    public sealed class StableGeometryCommand
    {
        public StableDemoAction Action = StableDemoAction.Create;
        public StableDemoShape Shape = StableDemoShape.Cube;
        public int Count = 1;
        public Vector3 Position = Vector3.zero;
        public Vector3 Rotation = Vector3.zero;
        public Vector3 Scale = Vector3.one;
        public string Color = "white";
        public string FormInteraction = string.Empty;
        public string OrganizationSchema = string.Empty;
        public string DesignPrinciple = string.Empty;
        public string SubPrinciple = string.Empty;
        public string SourceText = string.Empty;

        public static StableGeometryCommand Create(StableDemoShape shape, int count = 1, string color = "white")
        {
            return new StableGeometryCommand
            {
                Action = StableDemoAction.Create,
                Shape = shape,
                Count = Mathf.Clamp(count, 1, StableCommandParser.MaxSupportedCount),
                Color = string.IsNullOrWhiteSpace(color) ? "white" : color
            };
        }

        public static StableGeometryCommand Operation(StableDemoAction action)
        {
            return new StableGeometryCommand { Action = action, Count = 1 };
        }

        public static StableGeometryCommand Reset()
        {
            return new StableGeometryCommand { Action = StableDemoAction.Reset, Count = 1 };
        }
    }
}
