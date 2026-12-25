using System.Collections;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using CrabDesk.Core;
using CrabDesk.Runtime;
using Xunit;

namespace CrabDesk.Runtime.Tests;

public sealed class BoxExpansionRenderingTests
{
    [Theory]
    [InlineData(13, false, 1)]
    [InlineData(44, true, 1)]
    [InlineData(13, false, 1.25)]
    [InlineData(44, true, 1.25)]
    public void AcrylicUsesFinalColumnsAndDefersScrollbarUntilSettled(int count, bool scrollable, double scale)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { VerifyFrames(count, scrollable, scale); }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void VerifyFrames(int count, bool scrollable, double scale)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var runtime = (CrabDeskRuntime)RuntimeHelpers.GetUninitializedObject(typeof(CrabDeskRuntime));
        var monitor = new MonitorLayout { Id = "preview", DeviceName = "preview", DpiScale = scale,
            Bounds = new(0, 0, 500, 400), WorkArea = new(0, 0, 500, 400),
            PixelBounds = new(0, 0, 500 * scale, 400 * scale), PixelWorkArea = new(0, 0, 500 * scale, 400 * scale) };
        var state = new CrabDeskState();
        var box = new DesktopBox { MonitorId = monitor.Id, Bounds = new(0, 0, 396, 288) };
        box.Appearance.TitleBarHeight = 32;
        box.Appearance.IconSize = 42;
        state.Boxes.Add(box);
        var items = Enumerable.Range(0, count).Select(i => new DesktopItemRef
            { Key = new("file", i.ToString()), DisplayName = i.ToString(), ParsingName = "test" }).ToArray();
        typeof(CrabDeskRuntime).GetField("<State>k__BackingField", flags)!.SetValue(runtime, state);
        typeof(CrabDeskRuntime).GetField("<Items>k__BackingField", flags)!.SetValue(runtime, items);
        typeof(CrabDeskRuntime).GetField("<Monitors>k__BackingField", flags)!.SetValue(runtime, new[] { monitor });
        using var form = new DesktopBoxForm(runtime, monitor);
        form.SetAcrylicBackground(true);
        object Field(string name) => typeof(DesktopBoxForm).GetField(name, flags)!.GetValue(form)!;
        object? Call(string name, params object[] args) => typeof(DesktopBoxForm).GetMethod(name, flags)!.Invoke(form, args);
        ((IDictionary)Field("_boxItems"))[box.Id] = items;
        var icon = new Bitmap(42, 42);
        using (var g = Graphics.FromImage(icon)) g.Clear(Color.Lime);
        ((IDictionary)Field("_iconCache"))[Call("CreateIconBitmapKey", items[0], 42f)!] = icon;
        var animations = (IDictionary)Field("_heightAnimations");
        using var bitmap = DesktopLayerBitmapFactory.Create((int)(500 * scale), (int)(400 * scale));
        using var graphics = Graphics.FromImage(bitmap);
        graphics.ScaleTransform((float)scale, (float)scale);
        var backdropAlpha = -1;
        foreach (var (progress, closing) in new[] { (.32, false), (.32, true), (.9, false), (.99, false), (.9, true), (.99, false), (1d, false) })
        {
            // Freeze the clock at this frame without showing a desktop window.
            animations.Clear();
            box.ExpandOnHover = closing;
            if (progress < 1)
                animations[box.Id] = new DesktopBoxForm.BoxHeightAnimation(
                    32 + progress * 256, closing ? 32d : 288d, Stopwatch.GetTimestamp(), TimeSpan.FromDays(1));
            Call("RebuildGeometry");
            graphics.Clear(Color.Transparent);
            form.RenderOnIconLayer(graphics, new(0, 0, 500, 400));
            var geometry = ((IList)Field("_boxes"))[0]!;
            Assert.Equal(progress == 1 && scrollable, Call("GetScrollBarLayout", geometry) != null);
            var background = bitmap.GetPixel((int)(6 * scale), (int)(16 * scale));
            if (backdropAlpha < 0) backdropAlpha = background.A;
            Assert.True(backdropAlpha > 0);
            Assert.Equal(backdropAlpha, background.A);
            if (progress == .32)
            {
                // Halfway through the content fade the first icon blends with
                // the surface. A regular close keeps its original full intensity.
                var first = bitmap.GetPixel((int)(46 * scale), (int)(65 * scale));
                if (closing) Assert.True(first.G > 220);
                else Assert.InRange((int)first.G, 100, 200);
                continue;
            }
            // The fifth column is already inside the reveal at 90% width.
            Assert.True(bitmap.GetPixel((int)(350 * scale), (int)(65 * scale)).G > 220,
                $"Missing fifth icon at {progress:P0}, closing={closing}");
            if (!closing)
                Assert.NotNull(Call("GetItemAtPoint", geometry, new PointF(350, 65)));
        }
    }

    [Fact]
    public void ReversingDuringFadePreservesTheVisibleContent()
    {
        var box = new DesktopBox { Bounds = new(0, 0, 396, 288) };
        box.Appearance.TitleBarHeight = 32;
        var opening = new DesktopBoxForm.BoxHeightAnimation(32, 288, 0, TimeSpan.FromMilliseconds(280));
        var closing = new DesktopBoxForm.BoxHeightAnimation(114, 32, 0, TimeSpan.FromMilliseconds(110))
            .ContinueFrom(box, opening);
        var reopening = new DesktopBoxForm.BoxHeightAnimation(92, 288, 0, TimeSpan.FromMilliseconds(220))
            .ContinueFrom(box, closing);
        Assert.InRange(opening.ContentOpacity(box, 114), .49, .51);
        Assert.Equal(opening.ContentOpacity(box, 114), closing.ContentOpacity(box, 114));
        Assert.Equal(closing.ContentOpacity(box, 92), reopening.ContentOpacity(box, 92));
        Assert.Equal(1, reopening.ContentOpacity(box, 288));
    }

    [Fact]
    public void NarrowTitleMeetsTheSettledTextBoundsWithoutAJump()
    {
        var header = new RectangleF(50, 10, 180, 32);
        var settled = DesktopBoxForm.CalculateTitleTextBounds(header, centered: true);
        Assert.Equal(settled, DesktopBoxForm.AnimatedTitleBounds(header, header.Width, 1));
        var nearEnd = DesktopBoxForm.AnimatedTitleBounds(new(50, 10, 179.9f, 32), header.Width, .999);
        Assert.InRange(Math.Abs(settled.X - nearEnd.X), 0, .2f);
        Assert.InRange(Math.Abs(settled.Width - nearEnd.Width), 0, .2f);
    }

    [Fact]
    public void BoxExpansionStartsGentlyAndSettlesWithoutOvershoot()
    {
        Assert.InRange(DesktopMotion.ExpandBox(16d / DesktopMotion.OpenBoxMs), 0.001, .05);
        var previous = 0d;
        for (var i = 1; i <= 144; i++)
        {
            var value = DesktopMotion.ExpandBox(i / 144d);
            Assert.InRange(value, previous, 1);
            previous = value;
        }
        Assert.Equal(1, previous);
    }
}
