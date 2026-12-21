using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace MiG29SMTInstruments
{
    // The SMT's own start-up text on its centre display when you start cold on the ground (the cockpit's boot sequence, BootHandler): a modern
    // system self-test (Zhuk-ME, stores, datalink, jammer) instead of the game's. The game fills in the {...} fields; {hud_start} is where
    // the HUD comes on.
    [HarmonyPatch(typeof(BootHandler), "Start")]
    static class StartUpText
    {
        static void Prefix(BootHandler __instance)
        {
            try
            {
                if (!MiG29InstrumentsPlugin.OwnStartUp.Value || !GameManager.GetLocalAircraft(out var ac) || !Holes.IsMiG(ac)) return;
                var f = AccessTools.Field(typeof(BootHandler), "bootSequence");
                var stock = (BootSequence)f.GetValue(__instance);
                if (stock == null || stock.name.StartsWith("MiG29SMT_")) return;
                var own = UnityEngine.Object.Instantiate(stock);   // keeps the stock sounds and animation
                own.name = "MiG29SMT_" + stock.name;
                own.bootTitleText = "MIG-29SMT  BTS SELF TEST";   // the game's {platform_name} is its key, with underscores
                own.sequence = new List<BootSequence.BootSequenceElement>
                {
                    El(BootSequence.BootSequenceElementType.LINE_BY_LINE, 2f, "MFI-10 DISPLAYS ... OK\nBTsVM-486 ...... OK\nINS / GPS ....... OK\nRD-33 SER.3 ..... OK"),
                    El(BootSequence.BootSequenceElementType.LINE_BY_LINE, 2.5f, "ZHUK-ME RADAR ... {radar_status}\nSTORES .......... {hardpoint_status}\nJAMMER .......... {jammer_status}\nDESIGNATOR ...... {designator_status}{hud_start}"),
                    El(BootSequence.BootSequenceElementType.LINE_BY_LINE, 2f, "{new_line}\nPILOT {player_name}\nSIDE {faction}\nAREA {map_name}"),
                    El(BootSequence.BootSequenceElementType.INSTANTANEOUS, 1.5f, "SYSTEMS READY"),
                };
                f.SetValue(__instance, own);
            }
            catch (Exception e) { MiG29InstrumentsPlugin.Log.LogError(e); }
        }

        static BootSequence.BootSequenceElement El(BootSequence.BootSequenceElementType type, float duration, string text) =>
            new BootSequence.BootSequenceElement { type = type, duration = duration, text = text };
    }

    // "Pitbull" cue for the player's active radar missiles (the SMT's own R-77 and Taiga's R-77 and R-77-1). Until its own radar takes over a
    // fired missile flies on the jet's datalink, so keep pointing the radar at the target; once it is active ("MSL ACTIVE") you can turn
    // away. A line under the crosshair, like the R-27R hold-the-lock cue.
    public class R77Cue : MonoBehaviour
    {
        string text; float next, activeUntil;
        readonly HashSet<Missile> wasActive = new HashSet<Missile>();
        GUIStyle style, shadow;

        void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.2f;
            text = null;
            try
            {
                if (!MiG29InstrumentsPlugin.R77CueOn.Value) return;
                var hud = SceneSingleton<CombatHUD>.i; var ac = hud != null ? hud.aircraft : null;
                if (ac == null || !Holes.IsMiG(ac)) return;
                int datalink = 0; float soonest = -1f;
                foreach (var m in FindObjectsByType<Missile>(FindObjectsSortMode.None))
                {
                    if (m == null || m.owner != ac || m.disabled || m.GetSeekerType() != "ARH") continue;
                    if (m.seekerMode == Missile.SeekerMode.activeLock || m.seekerMode == Missile.SeekerMode.activeSearch)
                    {
                        if (wasActive.Add(m)) activeUntil = Time.unscaledTime + 3f;
                        continue;
                    }
                    datalink++;
                    if (UnitRegistry.TryGetUnit(m.targetID, out var t) && t != null && m.rb != null)
                    {
                        float d = Vector3.Distance(m.transform.position, t.transform.position);
                        float close = Vector3.Dot(m.rb.linearVelocity, (t.transform.position - m.transform.position).normalized);
                        // the seeker goes active about 10 km out (the stock active seekers' search range)
                        float tta = close > 30f ? Mathf.Max(0f, d - 10000f) / close : -1f;
                        if (tta >= 0f && (soonest < 0f || tta < soonest)) soonest = tta;
                    }
                }
                wasActive.RemoveWhere(m => m == null);
                if (datalink > 0)
                    text = (datalink > 1 ? $"{datalink} x R-77 on datalink: keep the radar on" : "R-77 on datalink: keep the radar on") +
                           (soonest >= 0f ? $"  (active in {Mathf.CeilToInt(soonest)} s)" : "");
                else if (Time.unscaledTime < activeUntil) text = "R-77 ACTIVE: free to turn";
            }
            catch (Exception e) { MiG29InstrumentsPlugin.Log.LogError(e); enabled = false; }
        }

        void OnGUI()
        {
            if (string.IsNullOrEmpty(text)) return;
            float scale = Screen.height / 1080f;
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                shadow = new GUIStyle(style); shadow.normal.textColor = new Color(0f, 0f, 0f, 0.8f);
            }
            style.fontSize = shadow.fontSize = Mathf.RoundToInt(20 * scale);
            style.normal.textColor = text.Contains("ACTIVE") ? new Color(0.45f, 1f, 0.5f) : new Color(1f, 0.78f, 0.3f);
            var r = new Rect(0f, Screen.height * 0.655f, Screen.width, 30f * scale);
            GUI.Label(new Rect(r.x + 2f * scale, r.y + 2f * scale, r.width, r.height), text, shadow);
            GUI.Label(r, text, style);
        }
    }
}
