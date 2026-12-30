using System.ComponentModel.DataAnnotations;

namespace StarterUI.Hosting;

public sealed class ApplicationOptions
{
    public const string Section = "Application";

    [Required, StringLength(100)]
    public string Name { get; set; } = string.Empty;

    public bool Dark { get; set; }
    public bool Compact { get; set; }

    [Range(1, 65535)]
    public int HttpsPort { get; set; } = 443;
}
