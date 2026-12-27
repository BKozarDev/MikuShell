using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MacShell
{
    // No idle render loop. WPF owns short, decorative transitions. The Dock uses the
    // same elapsed-time response for its foreground, background and neighbouring windows.
    static class Motion
    {
        internal static bool Enabled { get { return SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast; } }

        // Exact solution of a critically damped spring. Keep velocity when the user reverses direction.
        internal static bool Approach(ref double x, ref double velocity, double target, double rate, double dt)
        {
            if (x == target && velocity == 0) return false;
            double d = x - target, b = velocity + rate * d, decay = Math.Exp(-rate * dt);
            x = target + (d + b * dt) * decay;
            velocity = (velocity - rate * b * dt) * decay;
            if (Math.Abs(x - target) < 0.003 && Math.Abs(velocity) < 0.15)
            {
                x = target; velocity = 0; return false;
            }
            return true;
        }

        static readonly CubicEase ease = Ease();
        static CubicEase Ease()
        {
            var e = new CubicEase { EasingMode = EasingMode.EaseOut }; e.Freeze(); return e;
        }
        internal static DoubleAnimation Tween(double from, double to, int ms)
        {
            var a = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
            a.Freeze(); return a;
        }
        internal static void Tint(SolidColorBrush brush, Color to, int ms)
        {
            Color from = brush.Color;
            if (from.A == 0) from = Color.FromArgb(0, to.R, to.G, to.B);
            if (to.A == 0) to = Color.FromArgb(0, from.R, from.G, from.B);
            brush.Color = to;
            if (ms == 0 || from == to) { brush.BeginAnimation(SolidColorBrush.ColorProperty, null); return; }
            var a = new ColorAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
            a.Freeze(); brush.BeginAnimation(SolidColorBrush.ColorProperty, a);
        }

        // Lift the artwork inside a stable button. Reversals start at the currently drawn value.
        internal static void Lift(UIElement artwork, bool on)
        {
            var t = artwork.RenderTransform as TranslateTransform;
            if (!Enabled || !artwork.IsVisible)
            {
                if (t != null && !t.IsFrozen) { t.BeginAnimation(TranslateTransform.YProperty, null); t.Y = 0; }
                return;
            }
            if (t == null)
            {
                if (!on || artwork.RenderTransform != Transform.Identity) return;
                artwork.RenderTransform = t = new TranslateTransform();
            }
            if (t.IsFrozen) return;
            double y = t.Y;
            t.Y = on ? -2 : 0;
            t.BeginAnimation(TranslateTransform.YProperty, Tween(y, on ? -2 : 0, on ? 95 : 125));
        }
        internal static void Press(ScaleTransform scale, bool down, bool enabled)
        {
            double x = scale.ScaleX, y = scale.ScaleY;
            int ms = down ? 68 : 105;
            double w = down && enabled ? 1.12 : 1, h = down && enabled ? 0.96 : 1;
            scale.ScaleX = w; scale.ScaleY = h;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, enabled ? Tween(x, w, ms) : null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, enabled ? Tween(y, h, ms) : null);
        }

        // Translate only the inner content. The acrylic plate, shadow and native hit region stay put.
        // Each transition ends at the base value, so it needs no timer or completion callback.
        internal static readonly Entrance Start = new Entrance(9, 0.76, 150), Search = new Entrance(-4, 0.82, 115),
            Menu = new Entrance(-5, 0.8, 115), Card = new Entrance(4, 0.72, 130),
            Next = new Entrance(7, 0.68, 145), Previous = new Entrance(-7, 0.68, 145);
        internal sealed class Entrance
        {
            readonly double y, opacity;
            readonly DoubleAnimation move, fade;
            public Entrance(double y, double opacity, int ms)
            {
                this.y = y; this.opacity = opacity;
                move = Tween(y, 0, ms); fade = Tween(opacity, 1, (int)(0.8 * ms));
            }
            static TranslateTransform Layer(UIElement view)
            {
                var shift = view.RenderTransform as TranslateTransform;
                if (shift != null && !shift.IsFrozen) return shift;
                if (view.RenderTransform != null && view.RenderTransform != Transform.Identity) return null;
                view.RenderTransform = shift = new TranslateTransform();
                return shift;
            }
            // A reused window is cloaked for its first layout. Prepare that frame at the
            // beginning of the transition to avoid flashing the final state for one frame.
            public void Prepare(UIElement view)
            {
                Reset(view);
                if (!Enabled) return;
                var shift = Layer(view);
                if (shift != null) shift.Y = y;
                view.Opacity = opacity;
            }
            public void Play(UIElement view)
            {
                if (!Enabled) { Reset(view); return; }
                var shift = Layer(view);
                if (shift != null)
                {
                    shift.Y = 0;
                    shift.BeginAnimation(TranslateTransform.YProperty, move);
                }
                view.Opacity = 1;
                view.BeginAnimation(UIElement.OpacityProperty, fade);
            }
            public static void Reset(UIElement view)
            {
                var shift = view.RenderTransform as TranslateTransform;
                if (shift != null && !shift.IsFrozen)
                {
                    shift.BeginAnimation(TranslateTransform.YProperty, null); shift.Y = 0;
                }
                view.BeginAnimation(UIElement.OpacityProperty, null); view.Opacity = 1;
            }
        }
    }
}
