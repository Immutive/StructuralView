using System.Globalization;
using System.Runtime.CompilerServices;

namespace Immutive.Localization;

/// <summary>Prototype for independent resource resolution using .resx resources.</summary>
public static class ResourceResolver
{
    /// <summary>Reads a literal label, looking in the requested culture and then its parents.</summary>
    public static string? GetText(Type resourceType, string key, CultureInfo language)
    {
        ArgumentNullException.ThrowIfNull(resourceType);
        ArgumentNullException.ThrowIfNull(key);
        return ResourceText.Read(resourceType, key, language);
    }

    /// <summary>Looks up up to three ordered template keys in each culture before trying its parent.
    /// Null keys and missing or whitespace-only templates are ignored. No formatting is performed.
    /// Set exactLanguage to true to require a translation in the requested resource set.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string? FindTemplate(Type resourceType, CultureInfo language,
        string? firstKey, string? secondKey = null, string? thirdKey = null, bool exactLanguage = false)
    {
        ArgumentNullException.ThrowIfNull(resourceType);
        return ResourceText.FindTemplate(resourceType, language, firstKey, secondKey, thirdKey, exactLanguage);
    }
}
