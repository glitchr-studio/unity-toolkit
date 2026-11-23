using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using UnityEngine.UIElements;

namespace Forge.Toolkit
{
    /// <summary>The style classes the rows are given: a project names its own here and its sheet styles them.</summary>
    public sealed class HudClasses
    {
        public string Section = "hud-section", Row = "hud-row", Name = "hud-name", Slider = "hud-slider", Value = "hud-value";
        public string Toggle = "hud-toggle", Buttons = "hud-buttons", Button = "hud-button", On = "on", Number = "hud-number";
        /// <summary>Section names written in capitals.</summary>
        public bool UpperCaseSections;
    }

    /// <summary>One field marked [Hud], as the panel reads it.</summary>
    public sealed class HudField
    {
        public string Member, Label, Section, Tooltip, Format, Unit;
        public Type Type;
        public bool Ranged;
        public float Min, Max, Step;
        public int Order;
        internal Func<object, object> Get;
        internal Action<object, object> Set;
    }

    /// <summary>
    /// The rows of an object's [Hud] fields, made in a panel of the game (UI Toolkit). <see cref="Build"/> adds
    /// them, under their sections; <see cref="Refresh"/> shows the fields' values again (a value changed in the
    /// Inspector, or by the game); <see cref="Readout"/> writes one row's value another way ("orbit in 12 s").
    /// Hand-made parts of a panel stand beside these rows: build one section at a time and add them between, or
    /// make the rows one by one (<see cref="Make"/>) and put each where it belongs.
    /// </summary>
    public sealed class HudPanel
    {
        readonly List<Action> refresh = new List<Action>();
        readonly Dictionary<string, Func<float, string>> readouts = new Dictionary<string, Func<float, string>>();
        readonly Dictionary<string, VisualElement> rows = new Dictionary<string, VisualElement>();

        readonly Func<object> target;
        readonly HudClasses classes;
        readonly Action<string> changed;
        readonly List<HudField> fields;

        /// <summary>A panel's rows for <paramref name="target"/>'s [Hud] fields, none made yet: <see cref="Make"/>
        /// makes one, to be put wherever the panel wants it. <paramref name="changed"/> is told a field's name after
        /// the panel set it (what follows a change: a clamp, a rebuild).</summary>
        public HudPanel(object target, HudClasses classes = null, Action<string> changed = null)
            : this(target?.GetType(), () => target, classes, changed) { }

        /// <summary>The same for an object that may be another one later (a world made again): asked for at each
        /// read and each write.</summary>
        public HudPanel(Type type, Func<object> target, HudClasses classes = null, Action<string> changed = null)
        {
            this.target = target; this.classes = classes ?? new HudClasses(); this.changed = changed;
            fields = type != null ? Fields(type) : new List<HudField>();
        }

        /// <summary>The row of one field, by the field's name, made now (null: no such [Hud] field, or of a kind
        /// that has no row). Made once: asked again, the same row.</summary>
        public VisualElement Make(string member)
        {
            if (rows.TryGetValue(member, out var have)) return have;
            var f = fields.Find(x => x.Member == member);
            if (f == null) return null;
            var row = Make(f, target, classes, changed);
            if (row == null) return null;
            if (!string.IsNullOrEmpty(f.Tooltip)) row.tooltip = f.Tooltip;
            rows[member] = row;
            return row;
        }

        /// <summary>The row of one field, its value written by <paramref name="show"/> ("orbit in 12 s").</summary>
        public VisualElement Make(string member, Func<float, string> show)
        {
            readouts[member] = show;
            var row = Make(member);
            Refresh();
            return row;
        }

        /// <summary>How many rows were made.</summary>
        public int Count => rows.Count;
        /// <summary>The row made for a field, by the field's name (none: null).</summary>
        public VisualElement Row(string member) => rows.TryGetValue(member, out var r) ? r : null;

        /// <summary>The fields of a type marked [Hud], in the order of the panel.</summary>
        public static List<HudField> Fields(Type type)
        {
            var found = new List<(int token, HudField field)>();
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var members = new List<MemberInfo>();
            members.AddRange(type.GetFields(all)); members.AddRange(type.GetProperties(all));
            members.Sort((a, b) => a.MetadataToken.CompareTo(b.MetadataToken));
            // A [Header] names the section of the fields under it, marked [Hud] or not, as in the Inspector.
            string header = null;
            foreach (var m in members)
            {
                var h = m.GetCustomAttribute<HeaderAttribute>();
                if (h != null) header = h.header;
                var hud = m.GetCustomAttribute<HudAttribute>();
                if (hud == null) continue;
                var f = new HudField { Member = m.Name, Label = hud.Label ?? Words(m.Name), Section = hud.Section ?? header, Format = hud.Format, Unit = hud.Unit, Order = hud.Order, Step = hud.Step };
                f.Tooltip = m.GetCustomAttribute<TooltipAttribute>()?.tooltip;
                if (m is FieldInfo field) { f.Type = field.FieldType; f.Get = field.GetValue; f.Set = field.SetValue; }
                else if (m is PropertyInfo p && p.CanRead && p.CanWrite) { f.Type = p.PropertyType; f.Get = p.GetValue; f.Set = p.SetValue; }
                else continue;
                var range = m.GetCustomAttribute<RangeAttribute>();
                var min = m.GetCustomAttribute<MinAttribute>();
                // (The panel's own reach first: the Inspector's [Range] may be wider than a panel should offer.)
                f.Min = !float.IsNaN(hud.Min) ? hud.Min : range != null ? range.min : min != null ? min.min : float.NaN;
                f.Max = !float.IsNaN(hud.Max) ? hud.Max : range != null ? range.max : float.NaN;
                f.Ranged = !float.IsNaN(f.Min) && !float.IsNaN(f.Max) && f.Max > f.Min;
                found.Add((m.MetadataToken, f));
            }
            // By section as first met, then by Order, then as declared.
            var sections = new List<string>();
            foreach (var (_, f) in found) if (!sections.Contains(f.Section ?? "")) sections.Add(f.Section ?? "");
            found.Sort((a, b) =>
            {
                int s = sections.IndexOf(a.field.Section ?? "").CompareTo(sections.IndexOf(b.field.Section ?? ""));
                if (s != 0) return s;
                int o = a.field.Order.CompareTo(b.field.Order);
                return o != 0 ? o : a.token.CompareTo(b.token);
            });
            var list = new List<HudField>();
            foreach (var (_, f) in found) list.Add(f);
            return list;
        }

        /// <summary>
        /// The rows of <paramref name="target"/>'s [Hud] fields added to <paramref name="into"/>: all of them, each
        /// section under its name, or those of one <paramref name="section"/> alone (its name left to the caller with
        /// <paramref name="headers"/> off). <paramref name="changed"/> is told the field's name after the panel set it.
        /// </summary>
        public static HudPanel Build(VisualElement into, object target, HudClasses classes = null, string section = null, bool headers = true, Action<string> changed = null)
        {
            var panel = new HudPanel(target, classes, changed);
            if (into == null || target == null) return panel;
            classes = panel.classes;
            string open = null; bool first = true;
            foreach (var f in panel.fields)
            {
                if (section != null && !string.Equals(f.Section, section, StringComparison.OrdinalIgnoreCase)) continue;
                var row = panel.Make(f.Member);
                if (row == null) continue;
                if (headers && !string.IsNullOrEmpty(f.Section) && (first || f.Section != open))
                {
                    var title = new Label(classes.UpperCaseSections ? f.Section.ToUpperInvariant() : f.Section);
                    Classes(title, classes.Section);
                    into.Add(title);
                }
                open = f.Section; first = false;
                into.Add(row);
            }
            return panel;
        }

        /// <summary>Every row shows its field's value as it is now.</summary>
        public void Refresh() { foreach (var r in refresh) r(); }

        /// <summary>A row's value written another way than as a number (by the field's name).</summary>
        public void Readout(string member, Func<float, string> show) { readouts[member] = show; Refresh(); }

        VisualElement Make(HudField f, Func<object> target, HudClasses c, Action<string> changed)
        {
            var t = f.Type;
            if (t == typeof(bool))
            {
                var toggle = new Toggle(f.Label) { value = (bool)f.Get(target()) };
                Classes(toggle, c.Toggle);
                toggle.RegisterValueChangedCallback(e => { f.Set(target(), e.newValue); changed?.Invoke(f.Member); });
                refresh.Add(() => toggle.SetValueWithoutNotify((bool)f.Get(target())));
                return toggle;
            }
            if (t.IsEnum)
            {
                var row = new VisualElement(); Classes(row, c.Buttons);
                var values = Enum.GetValues(t); var buttons = new List<Button>();
                foreach (var v in values)
                {
                    var value = v;
                    var b = new Button(() => { f.Set(target(), value); changed?.Invoke(f.Member); Mark(); }) { text = t.GetField(v.ToString())?.GetCustomAttribute<InspectorNameAttribute>()?.displayName ?? Words(v.ToString()), focusable = false };
                    Classes(b, c.Button);
                    buttons.Add(b); row.Add(b);
                }
                void Mark()
                {
                    var now = f.Get(target());
                    for (int i = 0; i < buttons.Count; i++) buttons[i].EnableInClassList(c.On, Equals(values.GetValue(i), now));
                }
                Mark(); refresh.Add(Mark);
                return row;
            }
            bool whole = t == typeof(int);
            if (!whole && t != typeof(float) && t != typeof(double)) return null;   // (a colour, a text, an object: the Inspector's)
            float Read() => Convert.ToSingle(f.Get(target()), CultureInfo.InvariantCulture);
            void Write(float v) { f.Set(target(), whole ? (object)Mathf.RoundToInt(v) : t == typeof(double) ? (object)(double)v : v); changed?.Invoke(f.Member); }
            string format = f.Format ?? (whole ? "0" : !f.Ranged ? "0.##" : f.Max - f.Min >= 100f ? "0" : f.Max - f.Min >= 10f ? "0.0" : "0.00");
            string Shown(float v) => readouts.TryGetValue(f.Member, out var show) ? show(v) : v.ToString(format, CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(f.Unit) ? "" : " " + f.Unit);
            var line = new VisualElement(); Classes(line, c.Row);
            var name = new Label(f.Label); Classes(name, c.Name);
            line.Add(name);
            if (f.Ranged)
            {
                var slider = new Slider(f.Min, f.Max) { value = Read() };
                Classes(slider, c.Slider);
                var value = new Label(Shown(slider.value)); Classes(value, c.Value);
                slider.RegisterValueChangedCallback(e =>
                {
                    float v = Stepped(e.newValue, f.Min, f.Max, f.Step);
                    if (whole) v = Mathf.Round(v);
                    if (v != e.newValue) slider.SetValueWithoutNotify(v);
                    Write(v); value.text = Shown(v);
                });
                refresh.Add(() => { slider.SetValueWithoutNotify(Read()); value.text = Shown(slider.value); });
                line.Add(slider); line.Add(value);
            }
            else
            {
                // No reach given: a number to type.
                var number = new FloatField { value = Read(), isDelayed = true };
                Classes(number, c.Number);
                number.RegisterValueChangedCallback(e =>
                {
                    float v = !float.IsNaN(f.Min) ? Mathf.Max(f.Min, e.newValue) : e.newValue;
                    if (whole) v = Mathf.Round(v);
                    if (v != e.newValue) number.SetValueWithoutNotify(v);
                    Write(v);
                });
                refresh.Add(() => number.SetValueWithoutNotify(Read()));
                line.Add(number);
            }
            return line;
        }

        /// <summary>A slider's value held to its steps from the lower end (no step: as it is).</summary>
        public static float Stepped(float value, float min, float max, float step) =>
            step > 0f ? Mathf.Clamp(min + Mathf.Round((value - min) / step) * step, min, max) : value;

        static void Classes(VisualElement e, string names)
        {
            if (string.IsNullOrEmpty(names)) return;
            foreach (var n in names.Split(' ')) if (n.Length > 0) e.AddToClassList(n);
        }

        /// <summary>A name of code in words: discOuter and DiscOuter read "Disc outer", MilkyWay "Milky way", m_speed "Speed".</summary>
        public static string Words(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            if (name.StartsWith("m_")) name = name.Substring(2);
            name = name.TrimStart('_');
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char ch = name[i];
                bool starts = i > 0 && (ch == '_' || (char.IsUpper(ch) && (!char.IsUpper(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1])))) || (char.IsDigit(ch) && !char.IsDigit(name[i - 1])));
                if (ch == '_') { sb.Append(' '); continue; }
                if (starts && sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' ');
                bool acronym = char.IsUpper(ch) && ((i + 1 < name.Length && char.IsUpper(name[i + 1])) || (i > 0 && char.IsUpper(name[i - 1]) && (i + 1 == name.Length || !char.IsLower(name[i + 1]))));
                sb.Append(sb.Length == 0 ? char.ToUpperInvariant(ch) : acronym ? ch : char.ToLowerInvariant(ch));
            }
            return sb.ToString();
        }
    }
}
