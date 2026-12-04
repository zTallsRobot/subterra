using System;
using KSP.Localization;
using KSP.UI.Screens;
using UnityEngine;

namespace Subterra
{
    /// <summary>
    /// The Subterra Guide (Lucas: "añade una guia de subterra como la de AD"): what the mod does and how to use it, topic by
    /// topic, in its own toolbar button in the Space Center, flight, the map and the Tracking Station. Laid out as
    /// AsteroidalDetail's Asteroid Guide (topics on the left, the text on the right, previous and next), so the two read
    /// alike. The text is in the localization: <c>#Subterra_Help_&lt;topic&gt;_title</c> and <c>_text</c>, a literal
    /// <c>\n</c> for each line break. <c>guide = false</c> in Settings.cfg takes the button away.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public sealed class SubterraGuide : MonoBehaviour
    {
        /// <summary>The topics in order (each a pair of localization keys).</summary>
        public static readonly string[] Topics =
        {
            "Start", "Caves", "Worlds", "Underground", "Layers", "LayerMap", "Geology", "Radar", "Scansat", "Drilling",
            "Digging", "Explosives", "Winch", "Water", "Science", "Asteroids", "Achievements", "Compat", "Settings",
        };

        private const float TextWidth = 600f, Height = 560f;

        // The one button, whichever scene's addon made it (a scene change can start the next addon before this one goes).
        private static ApplicationLauncherButton lastButton;
        private static Texture2D icon;
        private static bool shown;
        private static int topic;

        private ApplicationLauncherButton button;
        private Rect window = new Rect(140f, 80f, 880f, 640f);
        private Vector2 listScroll, textScroll;
        private bool uiHidden;
        private GUIStyle body, title, topicStyle;

        private void Start()
        {
            GameScenes scene = HighLogic.LoadedScene;
            if (!Settings.Current.Guide || (scene != GameScenes.SPACECENTER && scene != GameScenes.FLIGHT && scene != GameScenes.TRACKSTATION))
            {
                Destroy(this);
                return;
            }

            GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
            GameEvents.onGUIApplicationLauncherUnreadifying.Add(OnUnready);
            GameEvents.onHideUI.Add(OnHide);
            GameEvents.onShowUI.Add(OnShow);
            if (ApplicationLauncher.Ready)
            {
                AddButton();
            }
        }

        private void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
            GameEvents.onGUIApplicationLauncherUnreadifying.Remove(OnUnready);
            GameEvents.onHideUI.Remove(OnHide);
            GameEvents.onShowUI.Remove(OnShow);
            RemoveButton();
        }

        private void OnHide() => uiHidden = true;

        private void OnShow() => uiHidden = false;

        private void OnUnready(GameScenes scene) => RemoveButton();

        private void AddButton()
        {
            if (button != null || ApplicationLauncher.Instance == null)
            {
                return;
            }

            if (lastButton != null)
            {
                ApplicationLauncher.Instance.RemoveModApplication(lastButton);
                lastButton = null;
            }

            button = lastButton = ApplicationLauncher.Instance.AddModApplication(() => shown = true, () => shown = false, null, null, null, null,
                ApplicationLauncher.AppScenes.SPACECENTER | ApplicationLauncher.AppScenes.FLIGHT | ApplicationLauncher.AppScenes.MAPVIEW
                | ApplicationLauncher.AppScenes.TRACKSTATION, Icon());
            if (shown)
            {
                button.SetTrue(false);
            }
        }

        private void RemoveButton()
        {
            if (button != null && ApplicationLauncher.Instance != null)
            {
                ApplicationLauncher.Instance.RemoveModApplication(button);
                if (ReferenceEquals(lastButton, button))
                {
                    lastButton = null;
                }
            }

            button = null;
        }

        private void OnGUI()
        {
            if (shown && !uiHidden && button != null)
            {
                window = GUILayout.Window(GetInstanceID(), window, Draw, Localizer.Format("#Subterra_Help_Title"));
            }
        }

        private void Draw(int id)
        {
            if (body == null)
            {
                body = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true };
                title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 15 };
                topicStyle = new GUIStyle(GUI.skin.button) { wordWrap = true, fixedHeight = 0f };
            }

            GUILayout.BeginHorizontal();
            listScroll = GUILayout.BeginScrollView(listScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Width(230f), GUILayout.Height(Height));
            for (int i = 0; i < Topics.Length; i++)
            {
                if (GUILayout.Toggle(topic == i, Localizer.Format("#Subterra_Help_" + Topics[i] + "_title"), topicStyle, GUILayout.Width(204f)) && topic != i)
                {
                    topic = i;
                    textScroll = Vector2.zero;
                }
            }

            GUILayout.EndScrollView();
            textScroll = GUILayout.BeginScrollView(textScroll, GUILayout.Width(TextWidth + 20f), GUILayout.Height(Height));
            GUILayout.Label(Localizer.Format("#Subterra_Help_" + Topics[topic] + "_title"), title);
            GUILayout.Label(Localizer.Format("#Subterra_Help_" + Topics[topic] + "_text").Replace("\\n", "\n"), body, GUILayout.Width(TextWidth));
            if (Topics[topic] == "Achievements")
            {
                // The list itself, from the save: done (when, by which craft) or not yet.
                GUILayout.Label(SubterraAchievements.ListText(), body, GUILayout.Width(TextWidth));
            }

            GUILayout.EndScrollView();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUI.enabled = topic > 0;
            if (GUILayout.Button(Localizer.Format("#Subterra_Help_Prev")))
            {
                topic--;
                textScroll = Vector2.zero;
            }

            GUI.enabled = topic < Topics.Length - 1;
            if (GUILayout.Button(Localizer.Format("#Subterra_Help_Next")))
            {
                topic++;
                textScroll = Vector2.zero;
            }

            GUI.enabled = true;
            if (GUILayout.Button(Localizer.Format("#Subterra_Help_Close")))
            {
                shown = false;
                button?.SetFalse(false);
            }

            GUILayout.EndHorizontal();
            GUI.DragWindow();
        }

        // A cutaway of a world: a ring, and inside it three bands of rock over a hot core (texture rows run bottom to top).
        private static Texture2D Icon()
        {
            if (icon != null)
            {
                return icon;
            }

            const int Size = 38;
            icon = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var pixels = new Color32[Size * Size];
            var ring = new Color32(235, 200, 140, 255);
            var bands = new[] { new Color32(205, 160, 105, 255), new Color32(170, 120, 80, 255), new Color32(130, 85, 60, 255) };
            var core = new Color32(255, 150, 60, 255);
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    double dx = x - 18.5, dy = y - 18.5, r = Math.Sqrt(dx * dx + dy * dy);
                    Color32 c = new Color32(0, 0, 0, 0);
                    if (r >= 15 && r <= 17.5)
                    {
                        c = ring;
                    }
                    else if (r < 15 && dy < 4)
                    {
                        // The lower part cut open: bands from the top of the cut down, the core at the bottom.
                        int band = (int)((4 - dy) / 4.5);
                        double fromCore = Math.Sqrt(dx * dx + (dy + 7) * (dy + 7));
                        c = fromCore < 5 ? core : bands[Math.Min(band, bands.Length - 1)];
                        if (fromCore >= 5 && Math.Abs((4 - dy) % 4.5) < 0.9)
                        {
                            c = new Color32(60, 40, 30, 255);
                        }
                    }

                    pixels[y * Size + x] = c;
                }
            }

            icon.SetPixels32(pixels);
            icon.Apply(false);
            return icon;
        }
    }
}
