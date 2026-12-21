using NvCrate.Core.Models;

namespace NvCrate.Core.Parsing;

public static class NgxModelClassifier
{
    private static readonly HashSet<string> CoreDlssModels = new(StringComparer.OrdinalIgnoreCase)
    {
        "dlss", "dlssd", "dlssg", "dlss_override", "dlisp"
    };

    private static readonly HashSet<string> RtxVideoModels = new(StringComparer.OrdinalIgnoreCase)
    {
        "vsr", "truehdr"
    };

    public static NgxModelCategory Classify(string modelName)
    {
        if (string.Equals(modelName, "config", StringComparison.OrdinalIgnoreCase))
        {
            return NgxModelCategory.Configuration;
        }

        if (CoreDlssModels.Contains(modelName))
        {
            return NgxModelCategory.CoreDlss;
        }

        if (RtxVideoModels.Contains(modelName))
        {
            return NgxModelCategory.RtxVideo;
        }

        if (modelName.StartsWith("sl_", StringComparison.OrdinalIgnoreCase))
        {
            return modelName.Contains("_override_", StringComparison.OrdinalIgnoreCase)
                ? NgxModelCategory.StreamlineOverride
                : NgxModelCategory.Streamline;
        }

        if (modelName.StartsWith("nvbcast", StringComparison.OrdinalIgnoreCase) ||
            modelName.StartsWith("nvbroadcast", StringComparison.OrdinalIgnoreCase))
        {
            return NgxModelCategory.Broadcast;
        }

        if (modelName.StartsWith("rise", StringComparison.OrdinalIgnoreCase))
        {
            return NgxModelCategory.ProjectRise;
        }

        return NgxModelCategory.Other;
    }

    public static bool IsOptionalSuite(string modelName)
    {
        NgxModelCategory category = Classify(modelName);
        return category is NgxModelCategory.Broadcast or NgxModelCategory.ProjectRise;
    }

    public static string? GetParentPackageModel(string modelName)
    {
        if (!modelName.StartsWith("sl_", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (string.Equals(modelName, "sl_sdk_0", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modelName, "sl_sdk_override_0", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return modelName.Contains("_override_", StringComparison.OrdinalIgnoreCase)
            ? "sl_sdk_override_0"
            : "sl_sdk_0";
    }
}

