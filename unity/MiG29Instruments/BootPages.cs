using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using MiG29SMTTools;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace MiG29SMTInstruments
{
    // The cold start on all three big screens, not only the game's text block on the tactical display. The game's BootHandler waits for the
    // first throttle movement and then runs its sequence (bootSequenceTime, 7 s); this follows the same clock:
    //   waiting for throttle: the screens are dark, a cursor blinks on each (no power to the displays yet)
    //   then each MFI-10 runs its own test: a colour-bar pattern, then its checks line by line, staggered across the three screens
    //     left:   display, air data, INS alignment (a bar), GPS, AHRS, autopilot -> PFD READY
    //     centre: the stores station by station, radar, jammer, designator, IFF, RWR -> WEAPONS READY
    //     right:  FADECs, both engines spooling (live RPM bars), generators, hydraulics, fuel, a caution lamp test -> ENG READY
    //   when the game's sequence ends the normal pages come up. Only with the SMT start-up text setting on.
    [HarmonyPatch(typeof(BootHandler))]
    static class SmtBoot
    {
        static bool waiting;
        static float t0 = -1f, length = 7f;
        internal static bool Radar, Jammer, Designator;

        [HarmonyPostfix, HarmonyPatch("Start")]
        static void Start(BootHandler __instance)
        {
            try
            {
                if (!BootHandler.IsBooting || !GameManager.GetLocalAircraft(out var ac) || !Holes.IsMiG(ac)) return;
                waiting = true; t0 = -1f;
                length = Mathf.Max(1f, __instance.bootSequenceTime);
                Radar = ac.radar != null;
                Jammer = ac.countermeasureManager != null && ac.countermeasureManager.TryGetRadarJammer(out _);
                Designator = ac.GetLaserDesignator() != null;
                OwnVideo(__instance);
            }
            catch (Exception e) { MiG29InstrumentsPlugin.Log.LogWarning($"boot screens: {e.Message}"); }
        }

        // The wireframe on the tactical display: the game plays a video of a low-poly wireframe jet there (a stand-in fighter for us). This
        // swaps in a video of the SMT's own airframe (MiG-29SMT_boot.webm next to this DLL, made by tools/boot_video.py), same size and
        // length, played at the speed the game sets for its own: the length is only known once the file is prepared.
        internal const string VideoFile = "MiG-29SMT_boot.webm";
        static void OwnVideo(BootHandler boot)
        {
            if (!MiG29InstrumentsPlugin.BootVideo.Value) return;
            var vp = Traverse.Create(boot).Field("bootVideoPlayer").GetValue<VideoPlayer>();
            string file = Path.Combine(Path.GetDirectoryName(typeof(SmtBoot).Assembly.Location) ?? "", VideoFile);
            if (vp == null || !File.Exists(file)) { if (vp != null) MiG29InstrumentsPlugin.Log.LogWarning($"boot video: {VideoFile} not found, the game's own plays"); return; }
            float playFor = Mathf.Max(0.5f, Mathf.Min(boot.bootVideoTime, boot.bootSequenceTime));
            vp.source = VideoSource.Url;
            vp.url = file;
            // prepared by the game when it switches the player on at the throttle (it is off until then, and cannot be prepared off)
            vp.prepareCompleted += p =>
            {
                if (p.length > 0) p.playbackSpeed = (float)p.length / playFor;
                MiG29InstrumentsPlugin.Log.LogInfo($"boot video: {Path.GetFileName(p.url)} {p.length:0.0} s, {p.width}x{p.height}, played over {playFor:0.0} s");
            };
            vp.errorReceived += (p, msg) => MiG29InstrumentsPlugin.Log.LogWarning($"boot video: {msg}");
            Widen(boot);
        }

        // The game's boot box takes only the left part of the tactical display (its width is the title bar's). For the SMT's own video it
        // spans the whole display: the box is widened to the screen, the divider line hidden until the start-up ends, and the start-up
        // text kept to the left edge, where the video leaves room (the jet is framed right of centre, boot_video.py).
        static GameObject hiddenDivider;
        const float TextShare = 0.40f;   // of the box's width, for the start-up text
        static void Widen(BootHandler boot)
        {
            try
            {
                var img = Traverse.Create(boot).Field("bootVideoImage").GetValue<RawImage>();
                var text = Traverse.Create(boot).Field("bootText").GetValue<TMPro.TextMeshProUGUI>();
                var content = img != null ? img.transform.parent as RectTransform : null;
                var screen = content != null ? content.parent as RectTransform : null;
                var canvas = screen != null ? screen.parent as RectTransform : null;
                if (canvas == null) return;
                // the box fits its width to the title text (a ContentSizeFitter): that is let go, and the width set to the display's
                var fitter = screen.GetComponent<ContentSizeFitter>();
                if (fitter != null) fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                LayoutRebuilder.ForceRebuildLayoutImmediate(screen);
                float before = screen.rect.width, margin = Mathf.Max(0f, screen.anchoredPosition.x);
                float width = canvas.rect.width - 2f * margin;
                var le = screen.GetComponent<LayoutElement>();
                if (le != null) { le.minWidth = width; le.preferredWidth = width; }
                screen.sizeDelta = new Vector2(width, screen.sizeDelta.y);
                foreach (Transform child in screen)   // the title and its bar, laid out to their own width
                {
                    var cle = child.GetComponent<LayoutElement>();
                    if (cle != null && cle.preferredWidth > 0f) cle.preferredWidth = width;
                    if (child is RectTransform crt && crt.anchorMin.x == crt.anchorMax.x) crt.sizeDelta = new Vector2(width, crt.sizeDelta.y);
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate(screen);
                if (text != null) { var t = text.rectTransform; t.anchorMax = new Vector2(TextShare, t.anchorMax.y); }
                // the box is wider than the 2:1 video: show the video's middle band at the box's own shape rather than stretch it
                // (boot_video.py frames the jet inside that band)
                var r = img.rectTransform.rect;
                if (r.height > 1f && r.width / r.height > 2f) { float band = 2f / (r.width / r.height); img.uvRect = new Rect(0f, 0.5f - band / 2f, 1f, band); }
                var divider = canvas.Find("VertDivider");
                if (divider != null && divider.gameObject.activeSelf) { divider.gameObject.SetActive(false); hiddenDivider = divider.gameObject; }
                MiG29InstrumentsPlugin.Log.LogInfo($"boot video: box {before:0} -> {screen.rect.width:0} x {screen.rect.height:0} (display {canvas.rect.width:0} x {canvas.rect.height:0}), video {img.rectTransform.rect.width:0} x {img.rectTransform.rect.height:0}, band {img.uvRect.height:0.00}");
            }
            catch (Exception e) { MiG29InstrumentsPlugin.Log.LogWarning($"boot video: could not widen the box ({e.Message})"); }
        }

        static void RestoreDivider() { if (hiddenDivider != null) hiddenDivider.SetActive(true); hiddenDivider = null; }

        [HarmonyPostfix, HarmonyPatch("StartScreens")]
        static void ScreensOn() => RestoreDivider();

        [HarmonyPostfix, HarmonyPatch("OnThrottleInit")]
        static void Go() { if (waiting) { waiting = false; t0 = Time.time; } }

        [HarmonyPostfix, HarmonyPatch("OnDestroy")]
        static void End() { waiting = false; t0 = -1f; RestoreDivider(); }

        /// <summary>-1: no start-up on the screens; 0..1: the self-test's progress (0 also while waiting for the throttle).</summary>
        internal static float Progress
        {
            get
            {
                if (!MiG29InstrumentsPlugin.OwnStartUp.Value) return -1f;
                if (waiting) return BootHandler.IsBooting ? 0f : -1f;
                if (t0 < 0f) return -1f;
                float p = (Time.time - t0) / length;
                if (p >= 1f || !BootHandler.IsBooting) { t0 = -1f; return -1f; }
                return Mathf.Max(p, 1e-4f);
            }
        }
        internal static bool Waiting => waiting && BootHandler.IsBooting;
    }

    static partial class Pages
    {
        // the start-up page of a screen, or false when that screen has none (it then draws its normal page)
        internal static bool Boot(string screen, Canvas c, FlightState s, float p)
        {
            if (screen != "pfd" && screen != "eng" && screen != "sms" && screen != "stby" && screen != "ufc") return false;
            c.Fill(0, 0, c.W, c.H, Black);
            if (SmtBoot.Waiting) { if (s.blink) c.Text(c.Left(c.H - 30, c.H - 10) + 10, c.H - 26, "-", DimGreen, 2); return true; }
            if (screen == "stby" || screen == "ufc")
            {
                if (p < 0.45f) return true;   // the small screens come on halfway
                c.Text(c.W / 2 - TW("TEST", 2) / 2, c.H / 2 - 7, "TEST", Green, 2);
                return true;
            }
            float start = screen == "pfd" ? 0f : screen == "sms" ? 0.04f : 0.08f;   // the three screens power up one after another
            if (p < start) return true;
            if (p < start + 0.10f) { ColourBars(c); return true; }
            string title = screen == "pfd" ? "MFI-10 L" : screen == "eng" ? "MFI-10 R" : "MFI-10 C";
            int top = c.H - 4;
            int x0 = c.Left(top - 24, top) + 4, x1 = c.Right(top - 24, top) - 4;
            c.Fill(x0, top - 24, x1 - x0, 24, DarkCyan);
            c.Text(x0 + 6, top - 19, title + " TEST", Cyan, 2);
            if (screen == "pfd") BootLeft(c, s, p, top - 34);
            else if (screen == "eng") BootRight(c, s, p, top - 34);
            else BootCentre(c, s, p, top - 34);
            return true;
        }

        static void ColourBars(Canvas c)
        {
            var bars = new[] { White, Yellow, Cyan, Green, Amber, Red, Sky, Grey };
            int w = Mathf.CeilToInt(c.W / (float)bars.Length);
            for (int i = 0; i < bars.Length; i++) c.Fill(i * w, 0, w, c.H, bars[i]);
        }

        // "LABEL ....... OK" across [x0, x1] at row y
        static void Check(Canvas c, int y, string label, string status, Color32 col, int xa = -1, int xb = -1)
        {
            int x0 = (xa >= 0 ? xa : c.Left(y, y + 14)) + 8, x1 = (xb >= 0 ? xb : c.Right(y, y + 14)) - 8;
            int chars = (x1 - x0) / 12;
            int dots = Mathf.Max(1, chars - label.Length - status.Length - 2);
            c.Text(x0, y, label + " " + new string('.', dots), White, 2);
            c.Text(x1 - TW(status, 2), y, status, col, 2);
        }

        static void Ok(Canvas c, int y, string label, int xa = -1, int xb = -1) => Check(c, y, label, "OK", Green, xa, xb);
        static void Status(Canvas c, int y, string label, bool fitted, bool required, int xa, int xb)
        {
            if (fitted) Ok(c, y, label, xa, xb);
            else Check(c, y, label, required ? "NOK" : "NONE", required ? Red : Grey, xa, xb);
        }

        static void Ready(Canvas c, float p, string text)
        {
            if (p < 0.88f) return;
            int y = 30, w = TW(text, 3) + 20, x = c.W / 2 - w / 2;
            c.Fill(x, y - 8, w, 37, DimGreen);
            c.Text(x + 10, y, text, Green, 3);
        }

        static void BootLeft(Canvas c, FlightState s, float p, int y)
        {
            const int row = 30;
            if (p >= 0.14f) Ok(c, y, "DISPLAY"); y -= row;
            if (p >= 0.20f) Ok(c, y, "AIR DATA"); y -= row;
            if (p >= 0.26f)
            {
                float a = Mathf.Clamp01((p - 0.26f) / 0.50f);
                if (a < 1f) Check(c, y, "INS ALIGN", Mathf.RoundToInt(a * 100f) + "%", Amber); else Ok(c, y, "INS ALIGN");
                y -= 22;
                int bx = c.Left(y, y + 12) + 8, bw = c.Right(y, y + 12) - 8 - bx;
                Bar(c, bx, y, bw, 12, a, a < 1f ? Amber : Green, -1f);
            }
            else y -= 22;
            y -= row;
            if (p >= 0.38f) Ok(c, y, "GPS A-737"); y -= row;
            if (p >= 0.52f) Ok(c, y, "AHRS"); y -= row;
            if (p >= 0.64f) Ok(c, y, "AUTOPILOT"); y -= row;
            if (p >= 0.78f) Check(c, y, "HDG", Mathf.RoundToInt(s.headingDeg).ToString("000"), White); y -= row;
            Ready(c, p, "PFD READY");
        }

        static void BootRight(Canvas c, FlightState s, float p, int y)
        {
            const int row = 30;
            if (p >= 0.20f) Ok(c, y, "FADEC L"); y -= row;
            if (p >= 0.25f) Ok(c, y, "FADEC R"); y -= row;
            if (p >= 0.32f)
            {
                foreach (var (label, rpm) in new[] { ("RPM L", s.rpmL), ("RPM R", s.rpmR) })
                {
                    Check(c, y, label, Mathf.RoundToInt(rpm) + "%", rpm > 55f ? Green : Amber);
                    y -= 22;
                    int bx = c.Left(y, y + 12) + 8, bw = c.Right(y, y + 12) - 8 - bx;
                    Bar(c, bx, y, bw, 12, rpm / 105f, rpm > 55f ? Green : Amber, 100f / 105f);
                    y -= row;
                }
            }
            else y -= 2 * (22 + row);
            if (p >= 0.46f) Ok(c, y, "GEN L / R"); y -= row;
            if (p >= 0.52f) Ok(c, y, "HYD 1 / 2"); y -= row;
            if (p >= 0.58f) Check(c, y, "FUEL", Mathf.RoundToInt(s.fuelKg) + " KG", White); y -= row;
            if (p >= 0.66f)
            {
                bool testing = p < 0.86f;
                Check(c, y, "LAMP TEST", testing ? "RUN" : "OK", testing ? Amber : Green);
                y -= 26;
                if (testing && s.blink)
                {
                    int cw = (c.W - 12) / 2, n = 0;
                    foreach (var (_, text, warn) in Cautions)
                    {
                        int col = n % 2, line = n / 2;
                        int ty = y - line * 22;
                        if (ty < 80) break;
                        string tt = text.Length > 9 ? text.Substring(0, 9) : text;
                        if (warn) c.Fill(4 + col * (cw + 4), ty - 3, cw, 19, WarnBack);
                        c.Text(8 + col * (cw + 4), ty, tt, warn ? Red : Amber, 2);
                        n++;
                    }
                }
            }
            Ready(c, p, "ENG READY");
        }

        static void BootCentre(Canvas c, FlightState s, float p, int y)
        {
            // wide and short: the stores on the left, the systems on the right
            const int row = 22;
            int half = c.W / 2;
            c.Clip(0, 0, half - 2, c.H);
            int ly = y;
            if (p >= 0.16f)
            {
                int n = Math.Max(1, s.stations.Count), i = 0;
                foreach (var (name, ammo, _, _) in s.stations)
                {
                    if (ly < 40) break;
                    if (p < 0.20f + 0.40f * i / n) break;
                    string nm = (name ?? "").ToUpperInvariant(); if (nm.Length > 8) nm = nm.Substring(0, 8);
                    Check(c, ly, nm, ammo > 0 ? "OK" : "EMPTY", ammo > 0 ? Green : Grey, 0, half);
                    ly -= row; i++;
                }
                if (s.stations.Count == 0) Check(c, ly, "STORES", "NONE", Grey, 0, half);
            }
            c.Clip(half + 2, 0, c.W, c.H);
            c.Fill(half - 1, 40, 2, y - 30, Grey);
            int ry = y;
            if (p >= 0.24f) Status(c, ry, "ZHUK-ME", SmtBoot.Radar, true, half, c.W); ry -= row;
            if (p >= 0.34f) Status(c, ry, "JAMMER", SmtBoot.Jammer, false, half, c.W); ry -= row;
            if (p >= 0.44f) Status(c, ry, "DESIG", SmtBoot.Designator, false, half, c.W); ry -= row;
            if (p >= 0.54f) Ok(c, ry, "IFF", half, c.W); ry -= row;
            if (p >= 0.62f) Ok(c, ry, "RWR L-150", half, c.W); ry -= row;
            if (p >= 0.70f) Ok(c, ry, "DATALINK", half, c.W); ry -= row;
            c.Clip(0, 0, c.W, c.H);
            if (p >= 0.88f)
            {
                const string t = "WEAPONS READY";
                int w = TW(t, 2) + 16, x = c.W / 2 - w / 2;
                c.Fill(x, 6, w, 28, DimGreen);
                c.Text(x + 8, 13, t, Green, 2);
            }
        }
    }
}

namespace MiG29SMTInstruments
{
    // The head-on drawing on the tactical display's stores panel (MainRight/WeaponPanel/frontProfile) shows the KR-67 the cockpit came
    // from; this puts in the SMT's own (MiG-29SMT_front.png next to this DLL, made by tools/front_profile.py, same 1024 x 256 layout).
    // The tactical display is built with the cockpit, so the screen driver asks every couple of seconds until it finds the panel.
    static class FrontProfile
    {
        internal const string File = "MiG-29SMT_front.png";
        static Sprite sprite;
        static bool missing;
        static float next;
        static Transform searchedFor; static int tries;   // a few looks per jet, not a scene-wide scan every 2 s for the whole flight
        static UnityEngine.UI.Image done;

        internal static void Tick(Transform aircraft)
        {
            if (missing || aircraft == null || Time.unscaledTime < next) return;
            if (done != null && done.sprite == sprite) return;
            if (aircraft != searchedFor) { searchedFor = aircraft; tries = 0; }
            if (++tries > 15) return;   // ~30 s after the jet spawned: the panel is there by then or not at all
            next = Time.unscaledTime + 2f;
            try
            {
                if (sprite == null)
                {
                    string path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(typeof(FrontProfile).Assembly.Location) ?? "", File);
                    if (!System.IO.File.Exists(path)) { missing = true; MiG29InstrumentsPlugin.Log.LogWarning($"stores panel: {File} not found, the KR-67's drawing stays"); return; }
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "MiG29SMT_front", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                    tex.LoadImage(System.IO.File.ReadAllBytes(path));
                    sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    sprite.name = "MiG29SMT_frontProfile";
                }
                // the tactical display is not under the jet in the scene: look through every image (only the player's cockpit has one;
                // this runs only while an SMT is the player's jet, and stops once it is done)
                foreach (var img in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Image>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (img.name != "frontProfile") continue;
                    img.sprite = sprite; done = img;
                    MiG29InstrumentsPlugin.Log.LogInfo($"stores panel: the SMT's front view in place of {img.transform.parent?.name}/frontProfile");
                    return;
                }
            }
            catch (Exception e) { missing = true; MiG29InstrumentsPlugin.Log.LogWarning($"stores panel: {e.Message}"); }
        }
    }
}
