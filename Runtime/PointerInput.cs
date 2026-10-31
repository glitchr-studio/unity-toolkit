// PointerInput.cs
//
// The mouse as the cameras read it, whichever input handling the project uses (Project Settings > Player > Active
// Input Handling): the Input System when the project has it and it is active, Unity's Input Manager otherwise.
// Positions and deltas are in pixels; the wheel is in notches (trackpads give fractions).

using UnityEngine;
using UnityEngine.EventSystems;
#if GLITCHART_STUDIO_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace GlitchArt.Studio
{
    static class PointerInput
    {
        public const int Left = 0, Right = 1, Middle = 2;

#if GLITCHART_STUDIO_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
        static UnityEngine.InputSystem.Controls.ButtonControl Button(int b)
        {
            var mouse = Mouse.current;
            if (mouse == null) return null;
            return b == Left ? mouse.leftButton : b == Right ? mouse.rightButton : mouse.middleButton;
        }

        public static bool Available => Mouse.current != null;
        public static Vector2 Position => Mouse.current?.position.ReadValue() ?? Vector2.zero;
        public static bool Held(int b) => Button(b)?.isPressed ?? false;
        public static bool Pressed(int b) => Button(b)?.wasPressedThisFrame ?? false;
        public static bool Released(int b) => Button(b)?.wasReleasedThisFrame ?? false;
        // The Input System reports 120 per wheel notch.
        public static float Wheel => (Mouse.current?.scroll.ReadValue().y ?? 0f) / 120f;
        public static bool Alt => Keyboard.current != null && Keyboard.current.altKey.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
        public static bool Available => Input.mousePresent;
        public static Vector2 Position => Input.mousePosition;
        public static bool Held(int b) => Input.GetMouseButton(b);
        public static bool Pressed(int b) => Input.GetMouseButtonDown(b);
        public static bool Released(int b) => Input.GetMouseButtonUp(b);
        public static float Wheel => Input.mouseScrollDelta.y;
        public static bool Alt => Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
#else
        public static bool Available => false;
        public static Vector2 Position => Vector2.zero;
        public static bool Held(int b) => false;
        public static bool Pressed(int b) => false;
        public static bool Released(int b) => false;
        public static float Wheel => 0f;
        public static bool Alt => false;
#endif

        /// <summary>True when the pointer is over a UI element: a press there is the UI's, not the camera's.</summary>
        public static bool OverUI => EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }
}
