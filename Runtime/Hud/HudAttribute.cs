using System;

namespace Forge.Toolkit
{
    /// <summary>
    /// Marks a field (or a property that can be set) for the game's own panel: <see cref="HudPanel"/> makes its row
    /// as the Inspector would, from what the field already says. A [Range] gives a slider, a bool a tick box, an enum
    /// a row of buttons (each named by its [InspectorName], or in words); a [Tooltip] is the row's hint; a [Header] over it names the section, as it does in the
    /// Inspector. A field without [Hud] is the Inspector's alone.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class HudAttribute : Attribute
    {
        /// <summary>The row's name (none: the field's, in words: discOuter reads "Disc outer").</summary>
        public string Label;
        /// <summary>The section it stands in (none: the [Header] over it, or over a field before it).</summary>
        public string Section;
        /// <summary>The slider's ends: where the field has no [Range], or to offer less in the panel than the
        /// Inspector does (a [Min] gives the lower one where neither does).</summary>
        public float Min = float.NaN, Max = float.NaN;
        /// <summary>The slider moves by this much at a time, from its lower end (0: freely).</summary>
        public float Step;
        /// <summary>How the value is written, as a number format ("0.0"); none: by the slider's reach.</summary>
        public string Format;
        /// <summary>What follows the value ("radii").</summary>
        public string Unit;
        /// <summary>Rows of a section are in the order of the fields; a lower number comes first.</summary>
        public int Order;

        public HudAttribute() { }
        public HudAttribute(string label) { Label = label; }
    }
}
