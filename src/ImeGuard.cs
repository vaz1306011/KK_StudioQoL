using UnityEngine;

namespace StudioQoL
{
    /// <summary>
    /// A Chinese / Japanese IME takes Shift for switching its own input mode, so Unity never sees Shift and
    /// Ctrl+Shift hotkeys don't work. Turns the IME off for the game window while no text field has focus,
    /// and gives it back as soon as one does so typing names still works.
    /// </summary>
    internal static class ImeGuard
    {
        private static bool _turnedOff;

        internal static void Update()
        {
            bool off = StudioQoLPlugin.DisableIme.Value && !StudioQoLPlugin.IsTyping() && GUIUtility.keyboardControl == 0;
            if (off)
            {
                if (Input.imeCompositionMode != IMECompositionMode.Off)
                    Input.imeCompositionMode = IMECompositionMode.Off;
                _turnedOff = true;
            }
            else if (_turnedOff)
            {
                // A focused uGUI InputField sets On itself, only undo our own Off
                if (Input.imeCompositionMode == IMECompositionMode.Off)
                    Input.imeCompositionMode = IMECompositionMode.Auto;
                _turnedOff = false;
            }
        }
    }
}
