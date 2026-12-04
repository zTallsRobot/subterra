using System.Collections.Generic;
using KSP.Localization;
using Subterra.Core.Environment;
using UnityEngine;

namespace Subterra
{
    /// <summary>
    /// A world's geologic time (Lucas: "añade el tema de unidades geologicas y escalas geologicas"), opened from the layer
    /// map's key. On the left the world's time scale (<see cref="GeologicTime.Scale"/>), youngest at the top and oldest at
    /// the bottom, every span the same height: by time, Kerbin's last 66 Myr would be a few pixels of a 4.6 Gyr bar. On the
    /// right a bar per layer and block, in the layer map's colours and in the key's order, from when its oldest rock formed
    /// to its youngest, against that same scale. Hovering over a span or a bar reads it under the chart. [Claude, revisar]
    /// </summary>
    public sealed class GeologyWindow
    {
        /// <summary>A layer as the window shows it.</summary>
        public struct Row
        {
            public string Name;
            public Color Colour;
            public LayerAge Age;
        }

        private const float Top = 48, ScaleWidth = 210, BarWidth = 14, BarGap = 5, Left = 10;
        private readonly int id;
        private Rect rect = new Rect(80, 120, 460, 300);
        private string body, title;
        private List<GeologicSpan> spans = new List<GeologicSpan>();
        private List<Row> rows = new List<Row>();
        private GUIStyle spanStyle, hintStyle, readStyle;
        private static Texture2D line;

        public GeologyWindow(int id)
        {
            this.id = id;
        }

        public bool Open { get; set; }

        /// <summary>The world shown, and its layers (null: none, and the window closes).</summary>
        public void Set(string bodyName, string displayName, List<Row> layers)
        {
            body = bodyName;
            if (body == null)
            {
                Open = false;
                return;
            }

            title = Localizer.Format("#Subterra_Geo_Title", displayName);
            spans = GeologicTime.Scale(body);
            rows = layers ?? new List<Row>();
        }

        public void OnGUI()
        {
            if (!Open || body == null || spans.Count == 0)
            {
                return;
            }

            float rowHeight = Mathf.Max(14, 360f / spans.Count);
            rect.width = Mathf.Max(460, Left + ScaleWidth + 20 + rows.Count * (BarWidth + BarGap) + 10);
            rect.height = Top + rowHeight * spans.Count + 6 + 38 + 58;
            rect = GUI.Window(id, rect, Draw, title);
        }

        private void Draw(int windowId)
        {
            if (GUI.Button(new Rect(rect.width - 24, 3, 20, 18), "x"))
            {
                Open = false;
            }

            spanStyle = spanStyle ?? new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            hintStyle = hintStyle ?? new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
            readStyle = readStyle ?? new GUIStyle(GUI.skin.label) { wordWrap = true, fontStyle = FontStyle.Bold };
            line = line ?? LineTexture();

            int n = spans.Count;
            float rowHeight = Mathf.Max(14, 360f / n);
            float barsLeft = Left + ScaleWidth + 20;
            GUI.Label(new Rect(Left, Top - 22, ScaleWidth, 20), Localizer.Format("#Subterra_Geo_Scale"));
            GUI.Label(new Rect(barsLeft, Top - 22, rect.width - barsLeft - 10, 20), Localizer.Format("#Subterra_Geo_Layers"));

            // The scale, youngest at the top; a faint line across the bars at each boundary.
            for (int i = 0; i < n; i++)
            {
                GeologicSpan span = spans[i];
                int r = n - 1 - i;
                var box = new Rect(Left, Top + r * rowHeight, ScaleWidth, rowHeight - 1);
                GUI.DrawTexture(box, LayerMap.Swatch(Color.HSVToRGB(0.08f + 0.5f * r / Mathf.Max(1, n - 1), 0.35f, 0.42f)), ScaleMode.StretchToFill);
                string name = GeologyText.Interval(span.Key);
                string read = name + ": " + Localizer.Format(span.ToMyr <= 0 ? "#Subterra_Geo_SpanNow" : "#Subterra_Geo_Span",
                    GeologyText.Age(span.FromMyr), GeologyText.Age(span.ToMyr));
                GUI.Label(new Rect(box.x + 4, box.y, box.width - 8, box.height), new GUIContent(rowHeight >= 28 ? name + "\n" + GeologyText.Age(span.FromMyr) : name, read), spanStyle);
                GUI.DrawTexture(new Rect(barsLeft - 6, box.yMax, rect.width - barsLeft - 4, 1), line, ScaleMode.StretchToFill);
            }

            // The layers, each a bar from its youngest rock (top) to its oldest (bottom).
            for (int k = 0; k < rows.Count; k++)
            {
                Row row = rows[k];
                float yYoung = Y(row.Age.YoungMyr, rowHeight), yOld = Y(row.Age.OldMyr, rowHeight);
                var bar = new Rect(barsLeft + k * (BarWidth + BarGap), yYoung, BarWidth, Mathf.Max(3, yOld - yYoung));
                GUI.DrawTexture(bar, LayerMap.Swatch(row.Colour), ScaleMode.StretchToFill);
                string read = row.Name + ": " + Localizer.Format("#Subterra_Log_Core_Age", GeologyText.Span(row.Age),
                    GeologyText.Intervals(body, row.Age), GeologyText.Unit(row.Age.Unit));
                GUI.Label(new Rect(bar.x - 2, bar.y - 2, bar.width + 4, bar.height + 4), new GUIContent(string.Empty, read));
            }

            float below = Top + rowHeight * n + 6;
            GUI.Label(new Rect(Left, below, rect.width - 2 * Left, 38), GUI.tooltip, readStyle);
            GUI.Label(new Rect(Left, below + 38, rect.width - 2 * Left, 56), Localizer.Format("#Subterra_Geo_Hint"), hintStyle);
            GUI.DragWindow();
        }

        // Where an age lies on the scale: the row of the span that holds it, the young bound at the row's top.
        private float Y(double myr, float rowHeight)
        {
            int n = spans.Count;
            for (int i = n - 1; i >= 0; i--)
            {
                GeologicSpan span = spans[i];
                if (myr <= span.FromMyr || i == 0)
                {
                    double width = span.FromMyr - span.ToMyr;
                    float frac = width > 0 ? Mathf.Clamp01((float)((myr - span.ToMyr) / width)) : 0;
                    return Top + (n - 1 - i + frac) * rowHeight;
                }
            }

            return Top + n * rowHeight;
        }

        private static Texture2D LineTexture()
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, new Color(1, 1, 1, 0.18f));
            t.Apply();
            return t;
        }
    }
}
