using Forge.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace ForgeToolkitSamples
{
    /// <summary>
    /// The Step Tour sample's game: a cube that turns, and a panel with its speed. It tells the player bar what it
    /// has: a HUD (IHudScene, its panel slides out with the bar's last button), its own clock (IHudTransport: play,
    /// pause, a step on) and a best view (IHudView: the camera button). The tour (Step Tour.json, a HudJsonTour
    /// behind the bar's Learn button) moves its speed with a slider and turns it back with an action, by name.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class SpinnerDemo : MonoBehaviour, IHudScene, IHudTransport, IHudView
    {
        [Tooltip("What turns.")] public Transform cube;
        [Tooltip("How fast it turns, in degrees a second.")] [Range(0f, 360f)] public float speed = 45f;
        [Tooltip("The camera the best view puts back.")] public Camera eye;

        bool spinning = true;
        Vector3 eyeAt; Quaternion eyeTurn;
        Slider slider;

        public bool Playing { get => spinning; set => spinning = value; }
        public bool CanStepBack => false;
        public void Step(int direction) { if (direction > 0 && cube != null) cube.Rotate(0f, 15f, 0f, Space.World); }

        public void BestView() { if (eye != null) eye.transform.SetPositionAndRotation(eyeAt, eyeTurn); }

        /// <summary>The cube turned back to where it started (the tour's last step calls it).</summary>
        public void ResetTurn() { if (cube != null) cube.rotation = Quaternion.identity; }

        void Awake() { if (eye != null) { eyeAt = eye.transform.position; eyeTurn = eye.transform.rotation; } }

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            if (root == null) return;
            root.Clear();
            // One panel (the class "panel": the bar slides it out and back, with a Keep box).
            var panel = new VisualElement();
            panel.AddToClassList(HudPlayerBar.PanelClass);
            var s = panel.style;
            s.position = Position.Absolute; s.left = 24; s.top = 24; s.width = 320;
            s.paddingLeft = s.paddingRight = 16; s.paddingTop = 14; s.paddingBottom = 30;
            s.backgroundColor = new Color(0.06f, 0.07f, 0.09f, 0.86f);
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 12;
            var title = new Label("Spinner") { style = { fontSize = 22, color = Color.white, unityFontStyleAndWeight = FontStyle.Bold } };
            slider = new Slider("Speed", 0f, 360f) { value = speed };
            slider.RegisterValueChangedCallback(e => speed = e.newValue);
            slider.labelElement.style.color = Color.white;
            panel.Add(title); panel.Add(slider);
            root.Add(panel);
        }

        void Update()
        {
            if (slider != null && !Mathf.Approximately(slider.value, speed)) slider.SetValueWithoutNotify(speed);
            if (spinning && cube != null && Application.isPlaying) cube.Rotate(0f, speed * Time.deltaTime, 0f, Space.World);
        }
    }
}
