using System.Globalization;

namespace NvCrate.Core.Models;

/// <summary>
/// Represents a packed NVIDIA NGX 32-bit version identifier: (major &lt;&lt; 16) | (minor &lt;&lt; 8) | patch.
/// Simple config folder versions (e.g. 1, 2) are represented by RawValue &lt; 256.
/// </summary>
public readonly record struct NgxVersion(uint RawValue) : IComparable<NgxVersion>
{
    public static readonly NgxVersion Zero = new(0);

    public int Major => (int)((RawValue >> 16) & 0xFFFF);
    public int Minor => (int)((RawValue >> 8) & 0xFF);
    public int Patch => (int)(RawValue & 0xFF);

    public bool IsSimpleInteger => RawValue < 0x100;

    public static NgxVersion FromComponents(int major, int minor, int patch)
    {
        if (major is < 0 or > 0xFFFF || minor is < 0 or > 0xFF || patch is < 0 or > 0xFF)
        {
            throw new ArgumentOutOfRangeException(nameof(major), $"Invalid NGX version components: {major}.{minor}.{patch}");
        }

        uint raw = ((uint)major << 16) | ((uint)minor << 8) | (uint)patch;
        return new NgxVersion(raw);
    }

    public static bool TryParseRaw(string? text, out NgxVersion version)
    {
        if (uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out uint raw))
        {
            version = new NgxVersion(raw);
            return true;
        }

        version = Zero;
        return false;
    }

    public static bool TryParseDisplay(string? text, out NgxVersion version)
    {
        version = Zero;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string trimmed = text.Trim();
        string[] parts = trimmed.Split('.');

        if (parts.Length == 1 && uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint single))
        {
            version = new NgxVersion(single);
            return true;
        }

        if (parts.Length is >= 2 and <= 4 &&
            int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int major) &&
            int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int minor))
        {
            int patch = 0;
            if (parts.Length >= 3 && !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out patch))
            {
                return false;
            }

            if (major is >= 0 and <= 0xFFFF && minor is >= 0 and <= 0xFF && patch is >= 0 and <= 0xFF)
            {
                version = FromComponents(major, minor, patch);
                return true;
            }
        }

        return false;
    }

    public string ToDisplayString()
    {
        if (RawValue == 0)
        {
            return "0.0.0";
        }

        if (IsSimpleInteger)
        {
            return RawValue.ToString(CultureInfo.InvariantCulture);
        }

        return $"{Major}.{Minor}.{Patch}";
    }

    public string ToRawFolderName() => RawValue.ToString(CultureInfo.InvariantCulture);

    public int CompareTo(NgxVersion other) => RawValue.CompareTo(other.RawValue);

    public override string ToString() => ToDisplayString();

    public static bool operator <(NgxVersion left, NgxVersion right) => left.RawValue < right.RawValue;
    public static bool operator >(NgxVersion left, NgxVersion right) => left.RawValue > right.RawValue;
    public static bool operator <=(NgxVersion left, NgxVersion right) => left.RawValue <= right.RawValue;
    public static bool operator >=(NgxVersion left, NgxVersion right) => left.RawValue >= right.RawValue;
}

