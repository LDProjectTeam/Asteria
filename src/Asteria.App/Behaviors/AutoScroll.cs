using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Asteria.App.Behaviors
{
    /// <summary>
    /// Enables browser-style middle-click autoscroll for every scrollable area
    /// inside the attached element (normally a window).
    /// </summary>
    public static class AutoScroll
    {
        public static readonly DependencyProperty IsEnabledProperty =
            DependencyProperty.RegisterAttached(
                "IsEnabled",
                typeof(bool),
                typeof(AutoScroll),
                new PropertyMetadata(false, OnIsEnabledChanged));

        private static readonly DependencyProperty ControllerProperty =
            DependencyProperty.RegisterAttached(
                "Controller",
                typeof(AutoScrollController),
                typeof(AutoScroll),
                new PropertyMetadata(null));

        public static bool GetIsEnabled(DependencyObject element)
            => (bool)element.GetValue(IsEnabledProperty);

        public static void SetIsEnabled(DependencyObject element, bool value)
            => element.SetValue(IsEnabledProperty, value);

        private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not FrameworkElement element)
                return;

            if (e.NewValue is true)
            {
                if (element.GetValue(ControllerProperty) is AutoScrollController)
                    return;

                var controller = new AutoScrollController(element);
                element.SetValue(ControllerProperty, controller);
                controller.Attach();
            }
            else if (element.GetValue(ControllerProperty) is AutoScrollController controller)
            {
                element.ClearValue(ControllerProperty);
                controller.Detach();
            }
        }
    }

    internal sealed class AutoScrollController
    {
        private const double DeadZone = 14;
        private const double MinMaxSpeed = 420;
        private const double MaxMaxSpeed = 5200;
        private const double MinRange = 90;

        private readonly FrameworkElement _root;
        private readonly Stopwatch _clock = new();

        private ScrollViewer? _target;
        private AdornerLayer? _adornerLayer;
        private AutoScrollAdorner? _adorner;
        private Point _originInRoot;
        private Point _originInTarget;
        private double _desiredVerticalOffset;
        private double _desiredHorizontalOffset;
        private double _verticalUnitsPerPixel = 1;
        private double _horizontalUnitsPerPixel = 1;
        private TimeSpan _lastFrameTime;
        private int _verticalDirection;
        private int _horizontalDirection;
        private bool _active;
        private bool _attached;

        public AutoScrollController(FrameworkElement root)
        {
            _root = root;
        }

        public void Attach()
        {
            if (_attached)
                return;

            _attached = true;
            _root.PreviewMouseDown += Root_PreviewMouseDown;
            _root.PreviewMouseUp += Root_PreviewMouseUp;
            _root.PreviewMouseWheel += Root_PreviewMouseWheel;
            _root.PreviewKeyDown += Root_PreviewKeyDown;
            _root.LostMouseCapture += Root_LostMouseCapture;
            _root.IsVisibleChanged += Root_IsVisibleChanged;
            _root.Unloaded += Root_Unloaded;

            if (_root is Window window)
            {
                window.Deactivated += Window_Deactivated;
                window.Closed += Window_Closed;
            }
        }

        public void Detach()
        {
            if (!_attached)
                return;

            Cancel();
            _attached = false;
            _root.PreviewMouseDown -= Root_PreviewMouseDown;
            _root.PreviewMouseUp -= Root_PreviewMouseUp;
            _root.PreviewMouseWheel -= Root_PreviewMouseWheel;
            _root.PreviewKeyDown -= Root_PreviewKeyDown;
            _root.LostMouseCapture -= Root_LostMouseCapture;
            _root.IsVisibleChanged -= Root_IsVisibleChanged;
            _root.Unloaded -= Root_Unloaded;

            if (_root is Window window)
            {
                window.Deactivated -= Window_Deactivated;
                window.Closed -= Window_Closed;
            }
        }

        private void Root_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_active)
            {
                // Any click ends the autoscroll session and is consumed, like in a browser.
                Cancel();
                e.Handled = true;
                return;
            }

            if (e.ChangedButton != MouseButton.Middle)
                return;

            if (!TryBegin(e))
                return;

            e.Handled = true;
        }

        private void Root_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            // Releasing the middle button keeps autoscroll active; swallow the
            // release so it cannot be interpreted as a click by the control below.
            if (_active && e.ChangedButton == MouseButton.Middle)
                e.Handled = true;
        }

        private void Root_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!_active)
                return;

            // Let the wheel scroll normally and leave autoscroll mode.
            Cancel();
        }

        private void Root_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!_active || IsModifierKey(e.Key))
                return;

            Cancel();
            e.Handled = true;
        }

        private void Root_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_active && !ReferenceEquals(Mouse.Captured, _root))
                Cancel();
        }

        private void Root_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is false)
                Cancel();
        }

        private void Root_Unloaded(object sender, RoutedEventArgs e)
            => Cancel();

        private void Window_Deactivated(object? sender, EventArgs e)
            => Cancel();

        private void Window_Closed(object? sender, EventArgs e)
            => Detach();

        private bool TryBegin(MouseButtonEventArgs e)
        {
            if (e.OriginalSource is not DependencyObject source)
                return false;

            var target = FindScrollViewer(source);
            if (target == null)
                return false;

            _target = target;
            _originInRoot = e.GetPosition(_root);
            _originInTarget = e.GetPosition(target);
            _desiredVerticalOffset = target.VerticalOffset;
            _desiredHorizontalOffset = target.HorizontalOffset;
            _verticalUnitsPerPixel = 1 / GetScrollUnitSize(target, Orientation.Vertical);
            _horizontalUnitsPerPixel = 1 / GetScrollUnitSize(target, Orientation.Horizontal);
            _verticalDirection = 0;
            _horizontalDirection = 0;
            _active = true;

            ShowAdorner();

            // Keep receiving pointer events while the cursor travels outside the window.
            Mouse.Capture(_root, CaptureMode.SubTree);

            _clock.Restart();
            _lastFrameTime = TimeSpan.Zero;
            CompositionTarget.Rendering += OnRendering;
            return true;
        }

        private void OnRendering(object? sender, EventArgs e)
        {
            if (!_active || _target == null)
                return;

            var target = _target;
            if (!target.IsLoaded || !target.IsVisible)
            {
                Cancel();
                return;
            }

            var now = _clock.Elapsed;
            var dt = (now - _lastFrameTime).TotalSeconds;
            _lastFrameTime = now;
            if (dt <= 0)
                return;
            if (dt > 0.05)
                dt = 0.05;

            var pointer = Mouse.GetPosition(_root);
            if (!ReferenceEquals(Mouse.Captured, _root)
                && (pointer.X < 0 || pointer.Y < 0
                    || pointer.X > _root.ActualWidth || pointer.Y > _root.ActualHeight))
            {
                // Capture failed (another element owns the mouse); stop at the window edge.
                Cancel();
                return;
            }

            var canScrollVertically = target.ScrollableHeight > 0.01;
            var canScrollHorizontally = target.ScrollableWidth > 0.01;
            if (!canScrollVertically && !canScrollHorizontally)
            {
                Cancel();
                return;
            }

            var deltaX = pointer.X - _originInRoot.X;
            var deltaY = pointer.Y - _originInRoot.Y;

            var viewportWidth = Math.Max(1, target.ActualWidth);
            var viewportHeight = Math.Max(1, target.ActualHeight);

            var velocityY = canScrollVertically
                ? ComputeVelocity(
                    deltaY,
                    Math.Max(MinRange, viewportHeight * 0.5),
                    Math.Clamp(viewportHeight * 2.8, MinMaxSpeed, MaxMaxSpeed))
                : 0;
            var velocityX = canScrollHorizontally
                ? ComputeVelocity(
                    deltaX,
                    Math.Max(MinRange, viewportWidth * 0.5),
                    Math.Clamp(viewportWidth * 2.8, MinMaxSpeed, MaxMaxSpeed))
                : 0;

            if (velocityY != 0)
            {
                _desiredVerticalOffset = Math.Clamp(
                    _desiredVerticalOffset + velocityY * _verticalUnitsPerPixel * dt,
                    0,
                    target.ScrollableHeight);
                if (Math.Abs(target.VerticalOffset - _desiredVerticalOffset) > 0.001)
                    target.ScrollToVerticalOffset(_desiredVerticalOffset);
            }

            if (velocityX != 0)
            {
                _desiredHorizontalOffset = Math.Clamp(
                    _desiredHorizontalOffset + velocityX * _horizontalUnitsPerPixel * dt,
                    0,
                    target.ScrollableWidth);
                if (Math.Abs(target.HorizontalOffset - _desiredHorizontalOffset) > 0.001)
                    target.ScrollToHorizontalOffset(_desiredHorizontalOffset);
            }

            var verticalDirection = velocityY < 0 ? -1 : velocityY > 0 ? 1 : 0;
            var horizontalDirection = velocityX < 0 ? -1 : velocityX > 0 ? 1 : 0;
            if (verticalDirection != _verticalDirection || horizontalDirection != _horizontalDirection)
            {
                _verticalDirection = verticalDirection;
                _horizontalDirection = horizontalDirection;
                _adorner?.SetDirections(verticalDirection, horizontalDirection);
            }
        }

        private static double ComputeVelocity(double delta, double range, double maxSpeed)
        {
            var distance = Math.Abs(delta);
            if (distance <= DeadZone)
                return 0;

            var t = Math.Clamp((distance - DeadZone) / Math.Max(1, range - DeadZone), 0, 1);
            var speed = maxSpeed * (0.12 + 0.88 * Math.Pow(t, 1.5));
            return Math.Sign(delta) * speed;
        }

        private void ShowAdorner()
        {
            if (_target == null)
                return;

            _adornerLayer = AdornerLayer.GetAdornerLayer(_target);
            if (_adornerLayer == null)
                return;

            _adorner = new AutoScrollAdorner(
                _target,
                _originInTarget,
                _target.ScrollableHeight > 0.5,
                _target.ScrollableWidth > 0.5);
            _adornerLayer.Add(_adorner);
        }

        private void HideAdorner()
        {
            if (_adorner != null && _adornerLayer != null)
                _adornerLayer.Remove(_adorner);

            _adorner = null;
            _adornerLayer = null;
        }

        private void Cancel()
        {
            if (!_active)
                return;

            _active = false;
            CompositionTarget.Rendering -= OnRendering;
            _clock.Stop();
            HideAdorner();
            _target = null;
            _verticalDirection = 0;
            _horizontalDirection = 0;

            if (ReferenceEquals(Mouse.Captured, _root))
                Mouse.Capture(null);
        }

        private static ScrollViewer? FindScrollViewer(DependencyObject source)
        {
            var current = source;
            while (current != null)
            {
                if (current is ScrollBar)
                    return null;

                if (current is ScrollViewer viewer
                    && !IsInputScrollViewer(viewer)
                    && CanAutoscroll(viewer))
                {
                    return viewer;
                }

                current = GetParent(current);
            }

            return null;
        }

        private static bool IsInputScrollViewer(ScrollViewer viewer)
            => viewer.TemplatedParent is TextBoxBase or PasswordBox;

        private static bool CanAutoscroll(ScrollViewer viewer)
            => viewer.IsVisible
               && viewer.IsEnabled
               && (viewer.ScrollableHeight > 0.5 || viewer.ScrollableWidth > 0.5);

        private static DependencyObject? GetParent(DependencyObject current)
        {
            if (current is Visual or Visual3D)
            {
                var visualParent = VisualTreeHelper.GetParent(current);
                if (visualParent != null)
                    return visualParent;
            }

            if (current is FrameworkContentElement frameworkContent)
                return frameworkContent.Parent ?? LogicalTreeHelper.GetParent(current);

            return LogicalTreeHelper.GetParent(current);
        }

        private static double GetScrollUnitSize(ScrollViewer viewer, Orientation orientation)
        {
            // Virtualizing panels scroll in item units instead of pixels.
            if (!viewer.CanContentScroll)
                return 1;

            if (viewer.Content is ItemsControl items && items.Items.Count > 0
                && items.ItemContainerGenerator.ContainerFromIndex(0) is FrameworkElement container)
            {
                var size = orientation == Orientation.Vertical
                    ? container.ActualHeight
                    : container.ActualWidth;
                if (size > 1)
                    return size;
            }

            return orientation == Orientation.Vertical ? 40 : 80;
        }

        private static bool IsModifierKey(Key key)
            => key is Key.LeftAlt or Key.RightAlt
                or Key.LeftCtrl or Key.RightCtrl
                or Key.LeftShift or Key.RightShift
                or Key.LWin or Key.RWin;
    }

    internal sealed class AutoScrollAdorner : Adorner
    {
        private const double Radius = 24;

        private static readonly Brush CircleFill = CreateBrush(Color.FromArgb(0xE6, 0x1F, 0x1F, 0x23));
        private static readonly Pen CirclePen = CreatePen(Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF), 1.4);
        private static readonly Pen InnerRingPen = CreatePen(Color.FromArgb(0x3D, 0xFF, 0xFF, 0xFF), 1);
        private static readonly Brush DotBrush = CreateBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF));
        private static readonly Brush DimArrowBrush = CreateBrush(Color.FromArgb(0x78, 0xFF, 0xFF, 0xFF));

        private readonly Point _origin;
        private readonly bool _canScrollVertically;
        private readonly bool _canScrollHorizontally;
        private int _verticalDirection;
        private int _horizontalDirection;

        public AutoScrollAdorner(
            UIElement adornedElement,
            Point origin,
            bool canScrollVertically,
            bool canScrollHorizontally)
            : base(adornedElement)
        {
            _origin = origin;
            _canScrollVertically = canScrollVertically;
            _canScrollHorizontally = canScrollHorizontally;
            IsHitTestVisible = false;
        }

        public void SetDirections(int verticalDirection, int horizontalDirection)
        {
            if (_verticalDirection == verticalDirection && _horizontalDirection == horizontalDirection)
                return;

            _verticalDirection = verticalDirection;
            _horizontalDirection = horizontalDirection;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            var center = _origin;
            drawingContext.DrawEllipse(CircleFill, CirclePen, center, Radius, Radius);
            drawingContext.DrawEllipse(null, InnerRingPen, center, Radius - 6, Radius - 6);
            drawingContext.DrawEllipse(DotBrush, null, center, 2.6, 2.6);

            var accent = ResolveAccentBrush();
            if (_canScrollVertically)
            {
                DrawArrow(drawingContext, center, new Vector(0, -1), _verticalDirection < 0 ? accent : DimArrowBrush);
                DrawArrow(drawingContext, center, new Vector(0, 1), _verticalDirection > 0 ? accent : DimArrowBrush);
            }

            if (_canScrollHorizontally)
            {
                DrawArrow(drawingContext, center, new Vector(-1, 0), _horizontalDirection < 0 ? accent : DimArrowBrush);
                DrawArrow(drawingContext, center, new Vector(1, 0), _horizontalDirection > 0 ? accent : DimArrowBrush);
            }
        }

        private static void DrawArrow(DrawingContext drawingContext, Point center, Vector direction, Brush brush)
        {
            var tip = center + direction * 15;
            var perpendicular = new Vector(-direction.Y, direction.X);
            var baseCenter = center + direction * 9.5;
            var left = baseCenter + perpendicular * 4.6;
            var right = baseCenter - perpendicular * 4.6;

            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                context.BeginFigure(tip, isFilled: true, isClosed: true);
                context.LineTo(left, isStroked: false, isSmoothJoin: false);
                context.LineTo(right, isStroked: false, isSmoothJoin: false);
            }

            geometry.Freeze();
            drawingContext.DrawGeometry(brush, null, geometry);
        }

        private static Brush ResolveAccentBrush()
        {
            if (Application.Current?.TryFindResource("AccentBrush") is Brush accent)
                return accent;

            return DotBrush;
        }

        private static SolidColorBrush CreateBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static Pen CreatePen(Color color, double thickness)
        {
            var brush = CreateBrush(color);
            var pen = new Pen(brush, thickness);
            pen.Freeze();
            return pen;
        }
    }
}
