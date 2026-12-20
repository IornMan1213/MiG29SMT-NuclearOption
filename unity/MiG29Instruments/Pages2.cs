using System;
using System.Collections.Generic;
using MiG29SMTTools;
using UnityEngine;

namespace MiG29SMTInstruments
{
    // More pages for the SMT's two big MFDs, stepped through with the MFD page keys (ScreenDriver):
    //   left:  flight display -> RADAR (B-scope: contacts by bearing and range, the lock, missiles in flight) -> MAP (heading-up threats)
    //   right: engines and warner -> ENG FUEL (engines and fuel in detail, fuel flow and time) -> DAMAGE (every part's health)
    // The tactical picture is read from the game once or twice a second (Tactical below), not per page draw.
    static partial class Pages
    {
        // ---------- what the jet's side knows, sampled at 2 Hz ----------
        static class Tactical
        {
            public struct Contact { public Unit u; public Vector3 rel; public float range, bearing, alt, speed; public bool locked, air; }
            public static readonly List<Contact> Air = new List<Contact>(), Ground = new List<Contact>();
            public static readonly List<(Vector3 rel, bool friendly, string name)> Bases = new List<(Vector3, bool, string)>();
            public static readonly List<(float tti, bool active)> Shots = new List<(float, bool)>();
            public static float RadarRange = 70000f;
            static float next;
            static Aircraft forAc;

            public static Aircraft Player { get { var h = SceneSingleton<CombatHUD>.i; return h != null ? h.aircraft : null; } }

            public static void Sample()
            {
                var ac = Player;
                if (ac == null || (ac == forAc && Time.unscaledTime < next)) return;
                forAc = ac; next = Time.unscaledTime + 0.5f;
                Air.Clear(); Ground.Clear(); Bases.Clear(); Shots.Clear();
                var hq = ac.NetworkHQ;
                if (hq == null) return;
                var me = ac.transform; var fwd = Vector3.ProjectOnPlane(me.forward, Vector3.up).normalized;
                if (ac.radar != null) RadarRange = Mathf.Max(20000f, ac.radar.GetRadarRange());
                var targets = ac.weaponManager != null ? ac.weaponManager.GetTargetList() : null;
                foreach (var u in UnityEngine.Object.FindObjectsByType<Unit>(FindObjectsSortMode.None))
                {
                    if (u == null || u == ac || u.disabled) continue;
                    if (u is Missile m)
                    {
                        if (m.owner == ac && m.GetSeekerType() == "ARH" || m.owner == ac && m.GetSeekerType() == "SARH")
                        {
                            var t = m.targetID; float tti = -1f;
                            if (UnitRegistry.TryGetUnit(t, out var tu) && tu != null && m.rb != null)
                            {
                                float d = Vector3.Distance(m.transform.position, tu.transform.position);
                                float close = Vector3.Dot(m.rb.linearVelocity - (tu.rb != null ? tu.rb.linearVelocity : Vector3.zero), (tu.transform.position - m.transform.position).normalized);
                                tti = close > 30f ? d / close : -1f;
                            }
                            Shots.Add((tti, m.seekerMode == Missile.SeekerMode.activeLock));
                        }
                        continue;
                    }
                    if (u is Building || u is Scenery) continue;
                    bool enemy = u.NetworkHQ != null && u.NetworkHQ != hq;
                    if (!enemy || hq.GetTrackingData(u.persistentID) == null) continue;
                    var rel = u.transform.position - me.position;
                    var flat = Vector3.ProjectOnPlane(rel, Vector3.up);
                    var c = new Contact
                    {
                        u = u, rel = rel, range = rel.magnitude, bearing = Vector3.SignedAngle(fwd, flat, Vector3.up),
                        alt = u.transform.position.y - Datum.LocalSeaY, speed = u.rb != null ? u.rb.linearVelocity.magnitude : 0f,
                        locked = targets != null && targets.Contains(u), air = u is Aircraft,
                    };
                    if (c.air) Air.Add(c); else if (u.radar != null) Ground.Add(c);
                }
                foreach (var ab in UnityEngine.Object.FindObjectsByType<Airbase>(FindObjectsSortMode.None))
                {
                    if (ab == null) continue;
                    var rel = ab.transform.position - me.position;
                    Bases.Add((rel, ab.CurrentHQ == hq, ""));
                }
            }
        }

        // ---------- RADAR: B-scope ----------
        public static void Radar(Canvas c, FlightState s)
        {
            Tactical.Sample();
            int W = c.W, H = c.H; c.Fill(0, 0, W, H, Black);
            int top = H - 40, bot = 110;
            int x0 = c.Left(bot, top) + 10, x1 = c.Right(bot, top) - 10;
            float scale = Tactical.RadarRange;
            foreach (var a in Tactical.Air) if (a.locked && a.range > scale * 0.9f) scale = Mathf.Min(150000f, a.range * 1.2f);
            float Az(float b) => Mathf.Lerp(x0, x1, Mathf.InverseLerp(-60f, 60f, b));
            float Rg(float r) => Mathf.Lerp(bot, top, Mathf.Clamp01(r / scale));
            // frame, range quarters, azimuth ticks
            c.Line(new Vector2(x0, bot), new Vector2(x1, bot), DimGreen, 2); c.Line(new Vector2(x0, top), new Vector2(x1, top), DimGreen, 2);
            c.Line(new Vector2(x0, bot), new Vector2(x0, top), DimGreen, 2); c.Line(new Vector2(x1, bot), new Vector2(x1, top), DimGreen, 2);
            for (int q = 1; q < 4; q++) { float y = Mathf.Lerp(bot, top, q / 4f); for (float x = x0; x < x1; x += 12) c.Fill((int)x, (int)y, 5, 2, DimGreen); }
            foreach (var b in new[] { -30f, 0f, 30f }) { float x = Az(b); for (float y = bot; y < top; y += 12) c.Fill((int)x, (int)y, 2, 5, DimGreen); }
            c.Text(x0 + 4, top + 8, "RDR " + (s.radarOn ? "ON" : "OFF"), s.radarOn ? Green : Grey, 2);
            string rs = Mathf.RoundToInt(scale / 1000f) + " KM"; c.Text(x1 - TW(rs, 2) - 4, top + 8, rs, Cyan, 2);
            // contacts
            Tactical.Contact? locked = null;
            foreach (var a in Tactical.Air)
            {
                if (Mathf.Abs(a.bearing) > 60f || a.range > scale) continue;
                int x = Mathf.RoundToInt(Az(a.bearing)), y = Mathf.RoundToInt(Rg(a.range));
                var col = a.locked ? Red : Yellow;
                c.Fill(x - 6, y - 6, 12, 12, col); c.Fill(x - 3, y - 3, 6, 6, Black);
                string alt = Mathf.RoundToInt(a.alt / 1000f).ToString(); c.Text(x + 10, y - 6, alt, col, 2);
                if (a.locked) { c.Circle(x, y, 14, Red); c.Circle(x, y, 13, Red); locked = a; }
            }
            // the lock and our missiles in flight
            int ly = bot - 26;
            if (locked.HasValue)
            {
                var l = locked.Value;
                c.Text(x0, ly, $"TGT {l.range / 1000f:0.0} KM  {Mathf.RoundToInt(l.alt)} M", Red, 2);
                c.Text(x0, ly - 24, $"SPD {Mathf.RoundToInt(l.speed * 3.6f)} KMH", White, 2);
            }
            else c.Text(x0, ly, "NO LOCK", Grey, 2);
            int shotsY = ly - 50;
            foreach (var (tti, active) in Tactical.Shots)
            {
                if (shotsY < 10) break;
                string t = active ? "MSL ACTIVE" : tti > 0f ? $"MSL {Mathf.CeilToInt(tti)} S" : "MSL";
                c.Text(x0, shotsY, t, active ? Green : Amber, 2); shotsY -= 22;
            }
            c.Text(c.Left(H - 22, H - 6) + 6, H - 20, "RADAR", Cyan, 2);
        }

        // ---------- MAP: heading-up threats round the jet ----------
        public static void Map(Canvas c, FlightState s)
        {
            Tactical.Sample();
            int W = c.W, H = c.H; c.Fill(0, 0, W, H, Black);
            int cx = W / 2, cy = H / 3;
            float px = Mathf.Min(W * 0.46f, H * 0.6f);              // pixels for the map radius
            const float Range = 60000f;
            float k = px / Range;
            for (int r = 1; r <= 3; r++) { c.Circle(cx, cy, px * r / 3f, DimGreen); }
            c.Text(cx + 4, cy + Mathf.RoundToInt(px / 3f) + 2, "20", DimGreen, 2); c.Text(cx + 4, cy + Mathf.RoundToInt(px * 2f / 3f) + 2, "40", DimGreen, 2);
            var ac = Tactical.Player; if (ac == null) return;
            var fwd = Vector3.ProjectOnPlane(ac.transform.forward, Vector3.up).normalized; var right = Vector3.Cross(Vector3.up, fwd);
            Vector2 P(Vector3 rel) => new Vector2(cx + Vector3.Dot(rel, right) * k, cy + Vector3.Dot(rel, fwd) * k);
            bool In(Vector2 p) => p.x > 4 && p.x < W - 4 && p.y > 4 && p.y < H - 30;
            foreach (var (rel, friendly, _) in Tactical.Bases)
            {
                var p = P(rel); if (!In(p)) continue;
                var col = friendly ? Green : Red;
                c.Fill((int)p.x - 7, (int)p.y - 7, 14, 14, col); c.Fill((int)p.x - 4, (int)p.y - 4, 8, 8, Black);
            }
            foreach (var g in Tactical.Ground)
            {
                var p = P(g.rel); if (!In(p)) continue;
                float rr = g.u.radar != null ? g.u.radar.GetRadarRange() * k * 0.5f : 0f;   // a SAM's reach: about half its radar's
                if (rr > 4f) c.Circle(p.x, p.y, rr, WarnBack);
                c.Tri(new Vector2(p.x, p.y + 9), new Vector2(p.x - 8, p.y - 6), new Vector2(p.x + 8, p.y - 6), Red);
            }
            foreach (var a in Tactical.Air)
            {
                var p = P(a.rel); if (!In(p)) continue;
                c.Circle(p.x, p.y, 6, a.locked ? Red : Amber); c.Circle(p.x, p.y, 5, a.locked ? Red : Amber);
            }
            // own jet
            c.Tri(new Vector2(cx, cy + 12), new Vector2(cx - 8, cy - 8), new Vector2(cx + 8, cy - 8), White);
            string hdg = Mathf.RoundToInt(Mathf.Repeat(s.headingDeg, 360f)).ToString("000");
            c.Text(cx - TW(hdg, 3) / 2, H - 30, hdg, White, 3);
            c.Text(c.Left(H - 22, H - 6) + 6, H - 20, "MAP", Cyan, 2);
        }

        // ---------- ENG FUEL: engines and fuel in detail ----------
        static float lastFuel = -1f, lastFuelT, flow;
        public static void EngFuel(Canvas c, FlightState s)
        {
            int W = c.W, H = c.H; c.Fill(0, 0, W, H, Black);
            float total = s.fuelKg + s.extFuelKg;
            float now = Time.time;
            if (lastFuel >= 0f && now - lastFuelT > 0.5f)
            {
                float rate = (lastFuel - total) / (now - lastFuelT) * 60f;
                if (rate >= 0f && rate < 2000f) flow = Mathf.Lerp(flow, rate, 0.3f);
                lastFuel = total; lastFuelT = now;
            }
            else if (lastFuel < 0f) { lastFuel = total; lastFuelT = now; }
            int y = H - 50, x0 = c.Left(60, H - 50) + 10, x1 = c.Right(60, H - 50) - 10;
            void Row(string label, string value, Color32 col) { c.Text(x0, y, label, Cyan, 2); c.Text(x1 - TW(value, 3), y - 2, value, col, 3); y -= 34; }
            Row("RPM L", Mathf.RoundToInt(s.rpmL) + "%", s.rpmL > 101f ? Red : Green);
            Row("RPM R", Mathf.RoundToInt(s.rpmR) + "%", s.rpmR > 101f ? Red : Green);
            Row("EGT L", Mathf.RoundToInt(s.egtL).ToString(), s.egtL > 880f || s.fireL ? Red : White);
            Row("EGT R", Mathf.RoundToInt(s.egtR).ToString(), s.egtR > 880f || s.fireR ? Red : White);
            y -= 10;
            Row("INTERNAL", Mathf.RoundToInt(s.fuelKg) + " KG", s.fuelFrac < 0.2f ? Amber : White);
            Row("DROP TANKS", s.extFuelKg > 0.5f ? Mathf.RoundToInt(s.extFuelKg) + " KG" : s.ptbEmpty ? "EMPTY" : "-", s.ptbEmpty ? Amber : White);
            Row("TOTAL", Mathf.RoundToInt(total) + " KG", White);
            Row("FLOW", Mathf.RoundToInt(flow) + " KG/MIN", White);
            string time = flow > 1f ? $"{Mathf.FloorToInt(total / flow)}:{Mathf.FloorToInt(total / flow * 60f % 60f):00}" : "--:--";
            Row("TIME", time, flow > 1f && total / flow < 10f ? Amber : Green);
            c.Text(c.Left(H - 22, H - 6) + 6, H - 20, "ENG FUEL", Cyan, 2);
        }

        // ---------- DAMAGE: every part's health ----------
        public static void Damage(Canvas c, FlightState s)
        {
            int W = c.W, H = c.H; c.Fill(0, 0, W, H, Black);
            var ac = Tactical.Player;
            c.Text(c.Left(H - 22, H - 6) + 6, H - 20, "DAMAGE", Cyan, 2);
            if (ac == null || ac.partLookup == null) return;
            int y = H - 50, x0 = c.Left(10, H - 50) + 8, x1 = c.Right(10, H - 50) - 8;
            var rows = new List<(string name, float frac, bool gone)>();
            foreach (var p in ac.partLookup)
            {
                if (p == null) continue;
                string n = p.name.Replace("_", " ").ToUpperInvariant();
                if (n.Length > 14) n = n.Substring(0, 14);
                float frac = Mathf.Clamp01(p.hitPoints / 100f);
                rows.Add((n, frac, p.IsDetached()));
            }
            rows.Sort((a, b) => (a.gone ? -1f : a.frac).CompareTo(b.gone ? -1f : b.frac));   // worst first
            foreach (var (name, frac, gone) in rows)
            {
                if (y < 12) break;
                var col = gone ? Red : frac < 0.35f ? Red : frac < 0.8f ? Amber : Green;
                c.Text(x0, y, name, col, 2);
                string v = gone ? "LOST" : Mathf.RoundToInt(frac * 100f) + "%";
                c.Text(x1 - TW(v, 2), y, v, col, 2);
                y -= 22;
            }
        }
    }
}
