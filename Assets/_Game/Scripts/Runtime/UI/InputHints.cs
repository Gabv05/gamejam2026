using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;

namespace GameJam
{
    /// <summary>
    /// Resolves "{Jump}"-style tokens in UI text to the current binding display string from the Input System actions,
    /// choosing the keyboard-and-mouse or gamepad binding by the last device the player pressed a button on.
    /// </summary>
    public static class InputHints
    {
        static readonly Regex Token = new Regex(@"\{(\w+)\}", RegexOptions.Compiled);
        static System.IDisposable anyPress;
        static bool lastWasGamepad;

        /// <summary>True when the last button press came from a gamepad (so hints show gamepad glyph names).</summary>
        public static bool UsingGamepad { get { EnsureTracking(); return lastWasGamepad; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { anyPress?.Dispose(); anyPress = null; lastWasGamepad = false; }

        static void EnsureTracking()
        {
            if (anyPress != null) return;
            anyPress = InputSystem.onAnyButtonPress.Call(c => lastWasGamepad = c.device is Gamepad);
        }

        /// <summary>The asset holding the Player action map: the controller's own asset, else the project-wide actions.</summary>
        public static InputActionAsset AssetFor(PlayerController controller)
        {
            InputAction jump = controller != null ? controller.JumpInput : null;
            if (jump != null && jump.actionMap != null && jump.actionMap.asset != null) return jump.actionMap.asset;
            return InputSystem.actions;
        }

        /// <summary>Replaces every {ActionName} with its binding text. Unknown names stay as "[Name]".</summary>
        public static string Resolve(string text, InputActionAsset asset)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return Token.Replace(text, m => BindingText(asset, m.Groups[1].Value));
        }

        public static string BindingText(InputActionAsset asset, string actionName)
        {
            InputAction action = asset != null ? asset.FindAction(actionName, false) : null;
            if (action == null) return "[" + actionName + "]";
            string group = UsingGamepad ? "Gamepad" : "Keyboard&Mouse";
            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding b = action.bindings[i];
                if (b.isComposite || b.isPartOfComposite) continue;
                if (string.IsNullOrEmpty(b.groups) || b.groups.IndexOf(group, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                string s = action.GetBindingDisplayString(i, InputBinding.DisplayStringOptions.DontIncludeInteractions);
                if (!string.IsNullOrEmpty(s)) return s;
            }
            string any = action.GetBindingDisplayString(InputBinding.DisplayStringOptions.DontIncludeInteractions);
            return string.IsNullOrEmpty(any) ? "[" + actionName + "]" : any;
        }
    }
}
