using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public sealed class HoloLensUwpManifestPostprocessor : IPostprocessBuildWithReport
{
    private const string LogPrefix = "[HL2 BOOT]";
    private static readonly XNamespace ManifestNamespace = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";

    public int callbackOrder => 900;

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report == null || report.summary.platform != BuildTarget.WSAPlayer)
            return;

        string manifestPath = ResolveManifestPath(report.summary.outputPath);
        if (string.IsNullOrEmpty(manifestPath))
        {
            Debug.LogWarning(LogPrefix + " UWP Package.appxmanifest was not found after build.");
            return;
        }

        try
        {
            bool changed = EnsureHoloLensCapabilities(manifestPath);
            Debug.Log(changed
                ? $"{LogPrefix} UWP manifest capabilities updated: {manifestPath}"
                : $"{LogPrefix} UWP manifest capabilities already present: {manifestPath}");
        }
        catch (Exception ex)
        {
            Debug.LogError($"{LogPrefix} Failed to update UWP manifest capabilities: {ex.Message}");
        }
    }

    private static string ResolveManifestPath(string outputPath)
    {
        if (string.IsNullOrEmpty(outputPath))
            return null;

        string directManifest = Path.Combine(outputPath, "Package.appxmanifest");
        if (File.Exists(directManifest))
            return directManifest;

        if (!Directory.Exists(outputPath))
            return null;

        string[] manifests = Directory.GetFiles(outputPath, "Package.appxmanifest", SearchOption.AllDirectories);
        return manifests.Length > 0 ? manifests[0] : null;
    }

    internal static bool EnsureHoloLensCapabilities(string manifestPath)
    {
        XDocument document = XDocument.Load(manifestPath, LoadOptions.PreserveWhitespace);
        XElement package = document.Root;
        if (package == null)
            throw new InvalidOperationException("Package root was missing.");

        bool changed = false;
        XElement capabilities = package.Element(ManifestNamespace + "Capabilities");
        if (capabilities == null)
        {
            capabilities = new XElement(ManifestNamespace + "Capabilities");
            package.Add(capabilities);
            changed = true;
        }

        changed |= RemovePrefixedSpatialPerceptionCapabilities(capabilities);
        changed |= EnsureCapability(capabilities, "internetClient");
        changed |= EnsureDeviceCapability(capabilities, "spatialPerception");

        if (changed)
            document.Save(manifestPath);

        return changed;
    }

    private static bool EnsureCapability(XElement capabilities, string name)
    {
        foreach (XElement child in capabilities.Elements(ManifestNamespace + "Capability"))
        {
            if ((string)child.Attribute("Name") == name)
                return false;
        }

        capabilities.Add(new XElement(ManifestNamespace + "Capability", new XAttribute("Name", name)));
        return true;
    }

    private static bool EnsureDeviceCapability(XElement capabilities, string name)
    {
        foreach (XElement child in capabilities.Elements(ManifestNamespace + "DeviceCapability"))
        {
            if ((string)child.Attribute("Name") == name)
                return false;
        }

        capabilities.Add(new XElement(ManifestNamespace + "DeviceCapability", new XAttribute("Name", name)));
        return true;
    }

    private static bool RemovePrefixedSpatialPerceptionCapabilities(XElement capabilities)
    {
        bool changed = false;
        List<XElement> children = new List<XElement>(capabilities.Elements());
        for (int i = 0; i < children.Count; i++)
        {
            XElement child = children[i];
            if (child.Name.LocalName != "DeviceCapability")
                continue;

            if (child.Name.Namespace == ManifestNamespace)
                continue;

            if ((string)child.Attribute("Name") == "spatialPerception")
            {
                child.Remove();
                changed = true;
            }
        }

        return changed;
    }
}
