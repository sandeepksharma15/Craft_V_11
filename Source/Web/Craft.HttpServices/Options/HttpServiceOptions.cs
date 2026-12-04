using System.Text.Json;

namespace Craft.HttpServices.Options;

public sealed class HttpServiceOptions
{
    #region Public Properties

    public JsonSerializerOptions JsonOptions { get; set; } = new(JsonSerializerDefaults.Web);
    public int MaximumResponseBytes { get; set; } = 4 * 1024 * 1024;
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    #endregion Public Properties
}
