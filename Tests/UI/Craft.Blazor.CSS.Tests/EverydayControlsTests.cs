using Bunit;
using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.CSS.Tests;

public sealed class EverydayControlsTests : BunitContext
{
    [Fact]
    public void Text_ShowsAdornmentsAndReportsImmediateChanges()
    {
        string? value = null;
        var field = Render<CraftTextInput>(parameters => parameters
            .Add(item => item.Label, "Distance")
            .Add(item => item.Prefix, "About")
            .Add(item => item.Suffix, "km")
            .Add(item => item.Immediate, true)
            .Add(item => item.CharacterCounter, true)
            .Add(item => item.Variant, CraftInputVariant.Filled)
            .Add(item => item.ValueChanged, next => value = next));

        field.Find("input[data-variant=Filled]").Input("123");
        Assert.Equal("123", value);
        Assert.Contains("3 characters", field.Markup);
        Assert.Contains("About", field.Markup);
        Assert.Contains("km", field.Markup);
    }

    [Fact]
    public void OneTimeCode_PreservesLeadingZerosAndLimitsLength()
    {
        string? code = null;
        var otp = Render<CraftOtpInput>(parameters => parameters
            .Add(item => item.Label, "Code")
            .Add(item => item.Length, 4)
            .Add(item => item.ValueChanged, next => code = next));

        otp.Find("input[autocomplete=one-time-code]").Input("00-34 5");
        Assert.Equal("0034", code);
    }

    [Fact]
    public void Password_StartsHiddenAndCanBeRevealed()
    {
        var password = Render<CraftPasswordInput>(parameters => parameters.Add(item => item.Label, "Password"));
        Assert.Equal("password", password.Find("input").GetAttribute("type"));
        password.Find("button").Click();
        Assert.Equal("text", password.Find("input").GetAttribute("type"));
        password.Find("input").Input("Example-pass12");
        Assert.Equal("4", password.Find("meter").GetAttribute("value"));
    }

    [Fact]
    public void TimePicker_RejectsUnavailableTimesAndFormatsNoon()
    {
        TimeOnly? result = null;
        var picker = Render<CraftTimePicker>(parameters => parameters
            .Add(item => item.Label, "Start")
            .Add(item => item.TwelveHour, true)
            .Add(item => item.Min, new TimeOnly(11, 30))
            .Add(item => item.Max, new TimeOnly(12, 30))
            .Add(item => item.Interval, 30)
            .Add(item => item.ValueChanged, next => result = next));

        Assert.Equal(4, picker.FindAll("option").Count);
        Assert.Contains("12:00 PM", picker.Markup);
        picker.Find("select").Change("12:15");
        Assert.Null(result);
        picker.Find("select").Change("12:00");
        Assert.Equal(new TimeOnly(12, 0), result);
    }

    [Fact]
    public void Range_ClampsAtOtherThumb()
    {
        CraftRange result = default;
        var range = Render<CraftRangeSlider>(parameters => parameters
            .Add(item => item.Label, "Limits")
            .Add(item => item.Value, new CraftRange(10, 20))
            .Add(item => item.ValueChanged, next => result = next));
        range.Find("input").Input("30");
        Assert.Equal(new CraftRange(20, 20), result);
    }

    [Fact]
    public void Tags_PreventCaseInsensitiveDuplicates()
    {
        var tags = Render<CraftTagInput>(parameters => parameters
            .Add(item => item.Label, "Topics")
            .Add(item => item.Value, ["Forest"]));
        tags.Find("input").Input(" forest ");
        tags.Find("button").Click();
        Assert.Contains("already exists", tags.Markup);
    }

    [Fact]
    public void Loading_PreventsAdditionalClicks()
    {
        var button = Render<CraftLoadingButton>(parameters => parameters
            .Add(item => item.Loading, true)
            .Add(item => item.OnClick, () => Assert.Fail("Busy button invoked.")));
        Assert.True(button.Find("button").HasAttribute("disabled"));
        Assert.Equal("true", button.Find("button").GetAttribute("aria-busy"));
    }

    [Fact]
    public async Task Undo_ConsumesAnActionOnceAndRespectsDismissal()
    {
        CraftNotificationService service = new();
        int actions = 0;
        EventCallback undo = EventCallback.Factory.Create(this, () => actions++);
        Guid first = service.Show("Removed", CraftTone.Info, undo);
        Guid second = service.Show("Removed", CraftTone.Info, undo);
        service.Dismiss(second);
        await service.UndoAsync(second);
        await service.UndoAsync(first);
        await service.UndoAsync(first);
        Assert.Equal(1, actions);
        Assert.Empty(service.Items);
    }
}
