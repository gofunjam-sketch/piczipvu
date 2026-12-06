using System.Windows;

namespace PicZipVu
{
    /// <summary>
    /// Static helper to show a brief toast overlay on any window.
    /// Call: ToastPopup.Show(someWindow, "message text");
    /// The window must contain a ToastOverlay control with x:Name="ToastOverlay".
    /// </summary>
    public static class ToastPopup
    {
        public static void Show(Window owner, string message)
        {
            if (owner == null) return;

            var overlay = owner.FindName("ToastOverlay") as ToastOverlay;
            if (overlay == null) return;

            overlay.Show(message);
        }
    }
}