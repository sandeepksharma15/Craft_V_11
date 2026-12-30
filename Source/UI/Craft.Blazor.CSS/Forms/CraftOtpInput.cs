using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.CSS;

public class CraftOtpInput : CraftTextInput
{
    [Parameter] public int Length { get; set; } = 6;

    public CraftOtpInput()
    {
        Immediate = true;
    }

    protected override bool Enhanced => true;
    protected override string InputClass => "craft-input craft-otp";

    protected override string Normalize(string text) => new(text.Where(char.IsAsciiDigit).Take(Length).ToArray());

    protected override void ConfigureRootAttributes(Dictionary<string, object> attributes)
    {
        base.ConfigureRootAttributes(attributes);
        if (Length is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(Length));

        attributes["type"] = "text";
        attributes["autocomplete"] = "one-time-code";
        attributes["inputmode"] = "numeric";
        attributes["pattern"] = $"[0-9]{{{Length}}}";
        attributes["data-craft-otp"] = Length;
    }
}
