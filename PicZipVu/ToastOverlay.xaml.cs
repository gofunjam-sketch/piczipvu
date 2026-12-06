using System;
using System.Timers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace PicZipVu
{
    /// <summary>
    /// A small overlay control that shows a toast-like message for a few seconds and auto-hides.
    /// Place this in any Window XAML and call ToastPopup.Show(owner, "message").
    /// </summary>
    public partial class ToastOverlay : UserControl
    {
        public ToastOverlay()
        {
            InitializeComponent();
        }

        private bool _isShowing;

        public void Show(string message)
        {
            ToastText.Text = message;
            ToastBorder.Visibility = Visibility.Visible;

            if (_isShowing)
            {
                // Still fading in/out — queue next hide via Timer to avoid overlap
            }

            _isShowing = true;

            var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200))
            {
                FillBehavior = FillBehavior.HoldEnd
            };

            var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(400))
            {
                BeginTime = TimeSpan.FromMilliseconds(2600),
                FillBehavior = FillBehavior.HoldEnd
            };

            var storyboard = new Storyboard();
            storyboard.Children.Add(fadeIn);
            storyboard.Children.Add(fadeOut);

            Storyboard.SetTarget(fadeIn, ToastBorder);
            Storyboard.SetTargetProperty(fadeIn, new PropertyPath("Opacity"));
            Storyboard.SetTarget(fadeOut, ToastBorder);
            Storyboard.SetTargetProperty(fadeOut, new PropertyPath("Opacity"));

            storyboard.Completed += OnStoryboardCompleted;
            storyboard.Begin();
        }

        private void OnStoryboardCompleted(object? sender, EventArgs e)
        {
            if (sender is Storyboard sb)
            {
                sb.Completed -= OnStoryboardCompleted;
            }

            ToastBorder.Visibility = Visibility.Collapsed;
            _isShowing = false;
        }
    }
}