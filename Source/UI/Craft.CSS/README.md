# Craft.CSS

The CSS in this checkout covers the layout grid and adaptive data grid. Use wwwroot/craft.css as a standalone stylesheet or load the packaged asset at `_content/Craft.CSS/craft.css`. Override the custom properties on an ancestor or in the craft.configuration layer. The table switches to labeled cards with a named inline-size container query. No browser resize service is needed.

```css
@layer craft.configuration {
    .my-workspace {
        --craft-color-primary: #244880;
        --craft-space-unit: .3rem;
        --craft-radius-base: .5rem;
    }
}
```
