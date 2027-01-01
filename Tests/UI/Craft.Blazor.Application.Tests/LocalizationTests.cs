using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Craft.Blazor.Application.Tests;

public sealed class LocalizationTests
{
    private static IConfiguration Configuration() => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?>
        {
            ["Workspace:Language"] = "en-US",
            ["Workspace:Name"] = "Service desk",
            ["Workspace:Intake"] = "false",
            ["Workspace:Translations:fr:Work"] = "Activité",
            ["Workspace:Translations:fr:Overview"] = "Résumé",
            ["Workspace:Translations:fr-FR:Overview"] = "Accueil"
        }).Build();

    [Fact]
    public void PersonalLanguageOverridesTenantAndResetRestoresInheritance()
    {
        var text = new ApplicationText(Configuration());
        WorkspaceSettings initial = text.Defaults.CreateSettings("Demo");
        WorkspaceSettings tenant = initial with { Language = "ar-EG" };
        Assert.Equal("Service desk", initial.Name);
        Assert.False(initial.Intake);

        text.Apply(tenant, new Appearance { Language = "fr-FR" });
        Assert.Equal("Accueil", text["Overview"]);
        Assert.Equal("Activité", text["Work"]);
        Assert.Equal("Préférences", text["Preferences"]);
        Assert.Equal("Unknown", text["Unknown"]);
        Assert.Equal("ltr", text.Direction);

        text.Apply(tenant, new Appearance());
        Assert.Equal("rtl", text.Direction);
        Assert.Equal("نظرة عامة", text["Overview"]);

        text.Apply(initial, new Appearance());
        Assert.Equal("en-US", text.Culture.Name);
        Assert.Equal("Overview", text["Overview"]);
    }

    [Fact]
    public void RemovedLanguagesFallBackWithoutChangingOtherSessionsOrAmbientCulture()
    {
        CultureInfo ambient = CultureInfo.CurrentCulture;
        IConfiguration configuration = Configuration();
        configuration["Workspace:SupportedCultures:0"] = "fr-FR";
        var french = new ApplicationText(configuration);
        var english = new ApplicationText(configuration);
        Assert.False(french.Defaults.Allows("ar-EG"));
        Assert.True(french.Defaults.Allows(null));
        french.Apply(new WorkspaceSettings("Test") { Language = "fr-FR" }, new Appearance { Language = "ar-EG" });
        english.Apply(new WorkspaceSettings("Test") { Language = "ar-EG" }, new Appearance());

        Assert.Equal("12,50", french.Format(12.5m, "N2"));
        Assert.Equal("12.50", english.Format(12.5m, "N2"));
        Assert.Equal("31/12/2026", french.Display(new DateOnly(2026, 12, 31)));
        Assert.Equal("12,5", french.Display(12.5m));
        Assert.Equal(ambient, CultureInfo.CurrentCulture);
    }

    [Theory]
    [InlineData("Workspace:Language", "invalid!")]
    [InlineData("Workspace:SupportedCultures:0", "x-missing")]
    [InlineData("Workspace:Name", "   ")]
    [InlineData("Workspace:Intake", "maybe")]
    public void RejectInvalidConfiguration(string key, string value)
    {
        IConfiguration configuration = Configuration();
        configuration[key] = value;
        Assert.Throws<InvalidOperationException>(() => new WorkspaceDefaults(configuration));
    }
}
