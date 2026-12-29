# Craft.CSS

Wrap your application in a `craft` class for typography, focus, density and theme defaults. Use wwwroot/craft.css as a standalone stylesheet or load the packaged asset at `_content/Craft.CSS/craft.css`. Override the custom properties on an ancestor or in the craft.configuration layer. The table switches to labeled cards with a named inline-size container query. No browser resize service is needed.

```css
@layer craft.configuration {
    .my-workspace {
        --craft-color-primary: #244880;
        --craft-space-unit: .3rem;
        --craft-radius-base: .5rem;
    }
}
```

## Customize a build

Copy `wwwroot/craft.config.css` to your application. Uncomment the properties you want to change and load that file after `craft.css`. Keep your copy outside the generated folder. Start with foreground and background pairs, primary and on-primary, font family, spacing unit, control height and corner radius. Check contrast in both themes.

Use `craft.config.advanced.css` for additional palette stops, type and spacing scales and component overrides. The templates show defaults as comments so unchanged values continue to inherit. For a nested workspace, scope the overrides to its wrapper. Custom properties containing `var()` resolve where they are declared, so change derived properties there as well.

```sh
python3 Source/UI/Craft.CSS/build.py --check
python3 Source/UI/Craft.CSS/build.py --dist artifacts/css --config my.config.css
```

The second command writes `Craft.CSS.zip` with the full stylesheet, individual layers, templates and a combined `craft.custom.css`. Maintainers edit `src/` and run the script without options to regenerate the checked-in web assets. Using the stylesheet requires no build tool.

See the [design guide](../../../docs/Craft-Blazor-Design.md) for container thresholds, sample routes and verification.
