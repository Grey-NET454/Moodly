using System;
using Microsoft.Maui.Controls;
using Moodly_2V.Services;

namespace Moodly_2V.Controls
{
    /// <summary>
    /// Gives a button tactile motion: it squeezes while held, springs back on release
    /// and lifts a little under the pointer. The scale it returns to is RestScale, so
    /// a selected button can keep a slightly larger footprint.
    /// </summary>
    public sealed class PressFeedbackBehavior : Behavior<View>
    {
        View? _view;
        PointerGestureRecognizer? _pointer;
        bool _pressed;
        bool _hovering;

        /// <summary>Scale the view sits at when nothing is happening.</summary>
        public double RestScale { get; set; } = 1.0;

        double TargetScale => _hovering && !_pressed ? RestScale * Motion.HoverScale : RestScale;

        /// <summary>
        /// Re-applies the rest scale right away. Changing <see cref="RestScale"/> alone
        /// does nothing visible until the next press or hover, so a button that just
        /// lost its selection would stay enlarged.
        /// </summary>
        public void Refresh()
        {
            if (_view == null) return;
            if (!Motion.Enabled)
            {
                _view.Scale = TargetScale;
                return;
            }

            // While held, the release handler will settle to the new value.
            if (_pressed) return;
            _ = _view.ScaleToAsync(TargetScale, Motion.PressOutMs, Easing.SpringOut);
        }

        protected override void OnAttachedTo(View bindable)
        {
            base.OnAttachedTo(bindable);
            _view = bindable;
            HookEvents(bindable, subscribe: true);

            // Hover is pointer-only; the gesture never consumes the tap, so clicks keep working.
            _pointer = new PointerGestureRecognizer();
            _pointer.PointerEntered += OnPointerEntered;
            _pointer.PointerExited += OnPointerExited;
            bindable.GestureRecognizers.Add(_pointer);
        }

        protected override void OnDetachingFrom(View bindable)
        {
            HookEvents(bindable, subscribe: false);

            if (_pointer != null)
            {
                _pointer.PointerEntered -= OnPointerEntered;
                _pointer.PointerExited -= OnPointerExited;
                bindable.GestureRecognizers.Remove(_pointer);
                _pointer = null;
            }

            _view = null;
            base.OnDetachingFrom(bindable);
        }

        void HookEvents(View bindable, bool subscribe)
        {
            switch (bindable)
            {
                case Button button:
                    if (subscribe) { button.Pressed += OnPressed; button.Released += OnReleased; }
                    else { button.Pressed -= OnPressed; button.Released -= OnReleased; }
                    break;
                case ImageButton imageButton:
                    if (subscribe) { imageButton.Pressed += OnPressed; imageButton.Released += OnReleased; }
                    else { imageButton.Pressed -= OnPressed; imageButton.Released -= OnReleased; }
                    break;
            }
        }

        void OnPressed(object? sender, EventArgs e)
        {
            _pressed = true;
            if (_view == null || !Motion.Enabled) return;
            _ = _view.ScaleToAsync(RestScale * Motion.PressScale, Motion.PressInMs, Easing.SinIn);
        }

        void OnReleased(object? sender, EventArgs e)
        {
            _pressed = false;
            if (_view == null) return;

            if (!Motion.Enabled)
            {
                _view.Scale = RestScale;
                return;
            }
            _ = _view.ScaleToAsync(TargetScale, Motion.PressOutMs, Easing.SpringOut);
        }

        void OnPointerEntered(object? sender, PointerEventArgs e)
        {
            _hovering = true;
            if (_pressed || _view == null || !Motion.Enabled) return;
            _ = _view.ScaleToAsync(RestScale * Motion.HoverScale, Motion.HoverMs, Easing.CubicOut);
        }

        void OnPointerExited(object? sender, PointerEventArgs e)
        {
            _hovering = false;
            if (_pressed || _view == null || !Motion.Enabled) return;
            _ = _view.ScaleToAsync(RestScale, Motion.HoverMs, Easing.CubicOut);
        }
    }
}
