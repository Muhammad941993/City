# icongen

One-off tool that draws the site's icons and the default share image from the teal pin logo.
The results are committed in `src/CityGuide.Web/wwwroot/` (`img/icon-*.png`, `img/share.png`, `apple-touch-icon.png`),
so you only need this if the logo or colours change.

```bash
dotnet run --project tools/icongen -- src/CityGuide.Web/wwwroot/img
```

`favicon.svg` is hand-written in `wwwroot/`; update it too if the logo changes. The share image has no text on purpose:
SkiaSharp cannot shape Arabic letters without an extra library, and unshaped Arabic looks broken.
