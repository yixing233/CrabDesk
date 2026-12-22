using Microsoft.Graphics.Canvas.Effects;
using Windows.UI.Composition;

// Optional reference for pixel comparisons. Never compiled into the application.
internal static class Win2DBlurReference
{
    internal static CompositionEffectFactory CreateFactory(Compositor compositor)
    {
        using var blur = new GaussianBlurEffect
        {
            Name = "BackdropBlur", BlurAmount = 0, BorderMode = EffectBorderMode.Hard,
            Source = new CompositionEffectSourceParameter("Backdrop")
        };
        return compositor.CreateEffectFactory(blur, ["BackdropBlur.BlurAmount"]);
    }
}
