using ClipMcp.Configuration;

namespace ClipMcp.Tests.Configuration;

public sealed class SystemLanguageTests
{
    [Theory]
    [InlineData(null, null, null, "de_DE.UTF-8", "de")]
    [InlineData(null, "en_US.UTF-8", null, "de_DE.UTF-8", "en")]   // LC_ALL wins over LANG
    [InlineData("fr:de:en", null, null, "en_US.UTF-8", "de")]     // first supported of LANGUAGE
    [InlineData(null, "C", null, "de_AT.UTF-8", "de")]            // "C" means no preference
    [InlineData(null, null, "C.UTF-8", null, null)]
    [InlineData(null, null, null, "fr_FR.UTF-8", null)]
    public void Reads_posix_locale_variables(string? language, string? lcAll, string? lcMessages, string? lang, string? expected)
    {
        var environment = new Dictionary<string, string?>
        {
            ["LANGUAGE"] = language, ["LC_ALL"] = lcAll, ["LC_MESSAGES"] = lcMessages, ["LANG"] = lang,
        };

        Assert.Equal(expected, SystemLanguage.FromEnvironment(name => environment.GetValueOrDefault(name)));
    }

    [Theory]
    [InlineData(0x0407, "de")] // de-DE
    [InlineData(0x0C07, "de")] // de-AT
    [InlineData(0x0409, "en")] // en-US
    [InlineData(0x040C, null)] // fr-FR
    public void Reads_the_primary_language_of_a_windows_language_id(int languageId, string? expected) =>
        Assert.Equal(expected, SystemLanguage.FromWindowsLanguageId((ushort)languageId));

    [Fact]
    public void Configured_language_wins() => Assert.Equal("de", SystemLanguage.Resolve("de-CH"));
}
