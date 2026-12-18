using System.Collections.Generic;
using BepInEx.Configuration;
using MiG29SMTTools;
using UnityEngine;

namespace MiG29SMTInstruments
{
    // TV-guided weapons (Taiga Arsenal's Kh-29T and KAB-500Kr; ported from the MiG-29 Pack): the seeker's picture on the centre MFD, in the style of War Thunder's
    // TV seeker screen. While a TV weapon is the selected station, a camera at the nose looks where the seeker looks: along the
    // boresight, slewed with the optional slew keys, or at the selected target once there is one. The lock key selects the unit under
    // the crosshair as the target (the game's own target selection, CombatHUD.SelectUnit), which is what the weapon's optical seeker
    // homes on once fired. After launch the screen shows the weapon's own nose view until it hits.
    // With no unit under the crosshair the lock key locks the ground point there instead (any spot, not just what the game counts as
    // a unit). The game's optical seeker, launched with no target, flies at a fixed point of its own (straight ahead) and never moves
    // it; the plugin sets that point (the seeker's knownPos) to the locked spot, so the game's own guidance flies the weapon there. In
    // flight the lock key moves the point to what is under the weapon's crosshair, and the slew keys steer it, as in War Thunder: the
    // weapon's picture looks at the aim point and the keys move it across the ground. Before launch, slewing drops a point lock. The
    // guidance runs where the weapon is simulated: single player or the host. A box on the HUD (OnGUI) shows where the seeker looks.
    // The picture is rendered about 12 times a second into a small texture, read back and turned grey (a TV seeker), and drawn by the
    // screen driver as a page (Pages.Tv) in place of the stores page; the rear cockpit's centre screen repeats it. The keys are
    // unbound by default (keyboard or HOTAS, like the flare and chaff keys). Visual and the player's aircraft only.
    // At night (the game's own rule for its night vision: before 05:36 or after 18:24) the seeker switches itself to an IR look:
    // the scenery with automatic gain, cool and dim, and every unit in view hot, drawn from its own meshes into a mask (one plain
    // colour per kind: aircraft and missiles hottest, buildings least), hidden where the terrain is in the way. The mode key steps
    // TV, IR white-hot, IR black-hot; the choice holds until the jet changes.
    public class TvSeeker : MonoBehaviour
    {
        public static ConfigEntry<KeyboardShortcut> SlewUp, SlewDown, SlewLeft, SlewRight, LockKey, ZoomKey, ModeKey;
        public static readonly HashSet<string> TvWeapons = new HashSet<string> { "Kh-29T", "KAB-500Kr" };   // WeaponInfo.weaponName or shortName

        public const int W = 160, H = 160;                // the picture read back (grey levels)
        public static readonly byte[] Frame = new byte[W * H];
        public static bool Active, Following, Locked, Zoomed, PointLocked;
        public static Vector3 Aim; public static bool AimValid;   // where the seeker looks, in the world (the HUD marker)
        public static Vector2 SlewNudge;   // slew held as if by the keys (x right, y up, -1..1): the dev driver's steering test
        public static float RangeKm, FovDeg;
        public enum Look { Tv, IrWhite, IrBlack }
        public static Look Mode;

        const float WideFov = 12f, NarrowFov = 3f, SlewRate = 10f, FrameRate = 12f;
        Camera cam; RenderTexture rt; Texture2D read;
        float az, el, nextFrame; bool slewed; int lastAmmo = -1;
        Missile followed;
        Aircraft jet; bool modeChosen;
        GlobalPosition? point;                 // the locked ground point
        Component followedSeeker; static System.Reflection.FieldInfo knownPos, knownVel;

        // IR: the hot mask, drawn with the units' own renderers in one plain colour per kind
        RenderTexture maskRt; Texture2D maskRead; Material[] heat; bool noHeatShader; int maskFlip;   // 0 not known yet, 1 as is, -1 upside down
        readonly Dictionary<Unit, Renderer[]> renderers = new Dictionary<Unit, Renderer[]>();
        readonly int[] hist = new int[256];
        static readonly float[] HeatLevels = { 1.00f, 0.88f, 0.70f };   // aircraft and missiles, vehicles and ships, buildings

        static bool IsTv(WeaponInfo wi) => wi != null && (TvWeapons.Contains(wi.weaponName ?? "") || TvWeapons.Contains(wi.shortName ?? ""));

        void Update()
        {
            try { Tick(); }
            catch (System.Exception e) { MiG29InstrumentsPlugin.Log.LogError($"TV seeker: {e}"); Active = false; enabled = false; }
        }

        void Tick()
        {
            var hud = SceneSingleton<CombatHUD>.i; var ac = hud != null ? hud.aircraft : null;
            bool smt = ac != null && Holes.IsMiG(ac);
            var ws = ac != null && ac.weaponManager != null ? ac.weaponManager.currentWeaponStation : null;
            if (ac != jet) { jet = ac; modeChosen = false; point = null; }
            bool tvSelected = smt && !ac.disabled && IsTv(ws?.WeaponInfo);

            // a TV weapon just fired: follow it (the closest new one of its kind near the jet)
            if (tvSelected && lastAmmo >= 0 && ws.Ammo < lastAmmo)
            {
                followed = FindNewWeapon(ac, ws.WeaponInfo);
                followedSeeker = point.HasValue && followed != null ? Seeker(followed) : null;
            }
            lastAmmo = tvSelected ? ws.Ammo : -1;
            if (followed != null && (followed.disabled || !followed.gameObject.activeInHierarchy)) { followed = null; followedSeeker = null; }
            if (followedSeeker != null && point.HasValue) Steer(followedSeeker, point.Value);   // every frame: it is the seeker's own aim point
            Following = followed != null;
            Active = tvSelected || Following;
            if (!Active) { slewed = false; AimValid = false; return; }

            if (Hotkeys.Down(ZoomKey)) Zoomed = !Zoomed;
            if (Hotkeys.Down(ModeKey)) { Mode = (Look)(((int)Mode + 1) % 3); modeChosen = true; }
            if (!modeChosen) Mode = IsNight() ? Look.IrWhite : Look.Tv;
            FovDeg = Following ? WideFov : (Zoomed ? NarrowFov : WideFov);
            Vector3 pos; Quaternion rot;
            if (Following)
            {
                pos = followed.transform.position + followed.transform.forward * 1.5f;
                rot = followed.transform.rotation;
                if (followedSeeker != null && point.HasValue)
                {
                    // in the loop, as in War Thunder: the weapon's picture looks at the aim point, and the slew keys move that point
                    // across the ground as the weapon sees it (the seeker flies to it: Steer, every frame)
                    var up = followed.transform.up;
                    rot = Quaternion.LookRotation(point.Value.ToLocalPosition() - pos, up);
                    float rate = SlewRate * 0.5f * Time.deltaTime;
                    float dAz = (Hotkeys.Held(SlewRight) ? rate : 0f) - (Hotkeys.Held(SlewLeft) ? rate : 0f) + SlewNudge.x * rate;
                    float dEl = (Hotkeys.Held(SlewUp) ? rate : 0f) - (Hotkeys.Held(SlewDown) ? rate : 0f) + SlewNudge.y * rate;
                    if ((dAz != 0f || dEl != 0f)
                        && Physics.Raycast(pos, rot * Quaternion.Euler(-dEl, dAz, 0f) * Vector3.forward, out var moved, 20000f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        point = moved.point.ToGlobalPosition();
                        rot = Quaternion.LookRotation(moved.point - pos, up);
                    }
                }
            }
            else
            {
                pos = ac.transform.TransformPoint(0f, -0.8f, 5.5f);
                float rate = SlewRate * (Zoomed ? 0.3f : 1f) * Time.deltaTime;
                float dAz = (Hotkeys.Held(SlewRight) ? rate : 0f) - (Hotkeys.Held(SlewLeft) ? rate : 0f);
                float dEl = (Hotkeys.Held(SlewUp) ? rate : 0f) - (Hotkeys.Held(SlewDown) ? rate : 0f);
                if (dAz != 0f || dEl != 0f) { slewed = true; point = null; }
                var targets = hud.GetTargetList();
                var target = targets != null && targets.Count > 0 ? targets[0] : null;
                if (target != null) point = null;   // a unit selected the game's way wins
                if ((target != null || point.HasValue) && !slewed)
                {
                    // tracking the selected target or the locked point: the seeker's angles follow it, so slewing starts from there
                    var at = target != null ? target.transform.position : point.Value.ToLocalPosition();
                    var local = ac.transform.InverseTransformDirection(at - pos);
                    az = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                    el = Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
                }
                az = Mathf.Clamp(az + dAz, -35f, 35f); el = Mathf.Clamp(el + dEl, -50f, 10f);
                rot = ac.transform.rotation * Quaternion.Euler(-el, az, 0f);
            }
            if (Time.time >= nextFrame)
            {
                nextFrame = Time.time + 1f / FrameRate;
                Render(pos, rot);
            }
            // range under the crosshair, and the lock
            Unit under = null; bool ground = false;
            var hitPoint = Vector3.zero;
            if (Physics.Raycast(pos, rot * Vector3.forward, out var hit, 20000f, ~0, QueryTriggerInteraction.Ignore))
            {
                RangeKm = hit.distance / 1000f;
                under = hit.collider.GetComponentInParent<Unit>();
                if (under == ac || under == followed) under = null;
                ground = under == null; hitPoint = hit.point;
                Aim = hit.point;
            }
            else { RangeKm = -1f; Aim = pos + rot * Vector3.forward * 8000f; }
            AimValid = true;
            if (Hotkeys.Down(LockKey))
            {
                if (!Following && under != null)
                {
                    hud.DeselectAll(false);
                    hud.SelectUnit(under);
                    point = null;
                    slewed = false;   // track it from here
                }
                else if (ground && (!Following || followedSeeker != null))
                {
                    // a point on the ground: no unit selected, so the weapon launches without a target and is steered to it
                    if (!Following) hud.DeselectAll(false);
                    point = hitPoint.ToGlobalPosition();
                    slewed = false;
                }
            }
            if (point.HasValue && point.Value.ToLocalPosition().sqrMagnitude > 1e12f) point = null;
            PointLocked = point.HasValue;
            var list = hud.GetTargetList();
            Locked = Following || PointLocked || (list != null && list.Count > 0);   // a fired weapon is on its way to what was locked
        }

        void Render(Vector3 pos, Quaternion rot)
        {
            if (cam == null)
            {
                rt = new RenderTexture(W, H, 16, RenderTextureFormat.ARGB32) { name = "MiG29_tv_seeker" };
                read = new Texture2D(W, H, TextureFormat.RGBA32, false);
                var go = new GameObject("MiG29_tv_seeker_cam");
                DontDestroyOnLoad(go);
                cam = go.AddComponent<Camera>();
                cam.enabled = false; cam.targetTexture = rt; cam.nearClipPlane = 2f; cam.farClipPlane = 25000f;
                var main = Camera.main;
                if (main != null) cam.cullingMask = main.cullingMask;
            }
            if (renderers.Count > 512) renderers.Clear();
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.fieldOfView = FovDeg;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            read.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
            RenderTexture.active = prev;
            var px = read.GetPixels32();
            int n = Mathf.Min(px.Length, Frame.Length);
            for (int i = 0; i < n; i++) Frame[i] = (byte)((77 * px[i].r + 150 * px[i].g + 29 * px[i].b) >> 8);
            // automatic gain: the darkest and brightest 2% set black and white (at night the picture is otherwise near black)
            System.Array.Clear(hist, 0, 256);
            for (int i = 0; i < n; i++) hist[Frame[i]]++;
            int lo = Percentile(n * 0.02f), hi = Mathf.Max(Percentile(n * 0.98f), lo + 8);
            if (Mode == Look.Tv)
            {
                // grey, with a little extra contrast round the middle, as a TV seeker shows it; the gain only lifts a dark picture
                if (hi > 160) { lo = 0; hi = 255; }
                for (int i = 0; i < n; i++)
                {
                    float g = Mathf.Clamp01((Frame[i] - lo) / (float)(hi - lo));
                    Frame[i] = (byte)(Mathf.Clamp01((g - 0.5f) * 1.3f + 0.5f) * 255f);
                }
                return;
            }
            // IR: the scenery cool and dim with a little sensor grain, the units' heat over it
            var mask = HeatMask(pos, rot);
            for (int i = 0; i < n; i++)
            {
                float g = 0.06f + 0.40f * Mathf.Clamp01((Frame[i] - lo) / (float)(hi - lo)) + Random.Range(-0.02f, 0.02f);
                if (mask != null && mask[i].r > 8) g = Mathf.Max(g, mask[i].r / 255f * (0.92f + 0.08f * g));
                g = Mathf.Clamp01(g);
                Frame[i] = (byte)((Mode == Look.IrBlack ? 1f - g : g) * 255f);
            }
        }

        int Percentile(float count)
        {
            int acc = 0;
            for (int i = 0; i < 256; i++) { acc += hist[i]; if (acc >= count) return i; }
            return 255;
        }

        static bool IsNight()
        {
            var level = NetworkSceneSingleton<LevelInfo>.i;
            return level != null && (level.timeOfDay < 5.6f || level.timeOfDay > 18.4f);
        }

        // Every unit in view drawn in its heat colour into the mask, with the seeker camera's view; units behind the terrain left out
        // (a ray from the seeker to the unit stops short on something else). Read back as the picture is. Without the plain-colour
        // shader the mask is the units' projected outlines instead.
        Color32[] HeatMask(Vector3 pos, Quaternion rot)
        {
            if (maskRt == null)
            {
                maskRt = new RenderTexture(W, H, 16, RenderTextureFormat.ARGB32) { name = "MiG29_tv_heat" };
                maskRead = new Texture2D(W, H, TextureFormat.RGBA32, false);
                var shader = Shader.Find("Hidden/Internal-Colored");
                if (shader == null) noHeatShader = true;
                else
                {
                    heat = new Material[HeatLevels.Length];
                    for (int k = 0; k < heat.Length; k++)
                    {
                        heat[k] = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                        heat[k].SetColor("_Color", new Color(HeatLevels[k], HeatLevels[k], HeatLevels[k], 1f));
                        heat[k].SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
                        heat[k].SetInt("_ZWrite", 1);
                        heat[k].SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                    }
                }
            }
            var cmd = new UnityEngine.Rendering.CommandBuffer { name = "MiG29 TV heat" };
            cmd.SetRenderTarget(maskRt);
            cmd.ClearRenderTarget(true, true, Color.black);
            cmd.SetViewProjectionMatrices(cam.worldToCameraMatrix, cam.projectionMatrix);
            var outlines = noHeatShader ? new List<(Rect r, float h)>() : null;
            Vector2 probe = Vector2.zero; float probeSize = 0f;
            var me = jet; var fired = followed;
            foreach (var u in UnitRegistry.allUnits)
            {
                if (u == null || u == me || u == fired || !u.gameObject.activeInHierarchy) continue;
                var c = u.transform.position;
                var vp = cam.WorldToViewportPoint(c);
                if (vp.z <= 0f || vp.z > 20000f || vp.x < -0.3f || vp.x > 1.3f || vp.y < -0.3f || vp.y > 1.3f) continue;
                if (!renderers.TryGetValue(u, out var rs)) renderers[u] = rs = HeatRenderers(u);
                if (rs.Length == 0) continue;
                var b = rs[0].bounds;
                foreach (var r in rs) if (r != null) b.Encapsulate(r.bounds);
                var to = b.center - pos; float d = to.magnitude;
                if (Physics.Raycast(pos, to / d, out var hit, d, ~0, QueryTriggerInteraction.Ignore)
                    && hit.distance < d - b.extents.magnitude && hit.collider.GetComponentInParent<Unit>() != u) continue;   // behind the terrain
                int kind = u is Aircraft || u is Missile ? 0 : u.GetType().Name.Contains("Building") ? 2 : 1;
                var bvp = cam.WorldToViewportPoint(b.center);
                float size = b.extents.magnitude / Mathf.Max(d, 1f);
                if (bvp.z > 0f && bvp.x > 0.05f && bvp.x < 0.95f && Mathf.Abs(bvp.y - 0.5f) > 0.08f && size > probeSize) { probeSize = size; probe = bvp; }
                if (outlines != null)
                {
                    float half = size / (FovDeg * Mathf.Deg2Rad * 0.5f) * 0.5f;
                    outlines.Add((new Rect(bvp.x - half * 0.8f, bvp.y - half * 0.5f, half * 1.6f, half), HeatLevels[kind]));
                    continue;
                }
                foreach (var r in rs)
                    if (r != null && r.enabled && r.gameObject.activeInHierarchy)
                        for (int sub = 0; sub < r.sharedMaterials.Length; sub++) cmd.DrawRenderer(r, heat[kind], sub, 0);
            }
            if (outlines != null) { cmd.Release(); return Outlines(outlines); }
            Graphics.ExecuteCommandBuffer(cmd);
            cmd.Release();
            var prev = RenderTexture.active;
            RenderTexture.active = maskRt;
            maskRead.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
            RenderTexture.active = prev;
            var m = maskRead.GetPixels32();
            // a command buffer's render may come out upside down against the camera's on some graphics APIs: the biggest unit away from
            // the middle row tells which way, once
            if (maskFlip == 0 && probeSize > 0f)
            {
                bool asIs = Hot(m, probe.x, probe.y), flipped = Hot(m, probe.x, 1f - probe.y);
                if (asIs != flipped) maskFlip = asIs ? 1 : -1;
            }
            if (maskFlip == -1)
                for (int y = 0; y < H / 2; y++)
                    for (int x = 0; x < W; x++) { int a = y * W + x, z = (H - 1 - y) * W + x; var t = m[a]; m[a] = m[z]; m[z] = t; }
            return m;
        }

        static bool Hot(Color32[] m, float u, float v)
        {
            int x = Mathf.Clamp((int)(u * W), 0, W - 1), y = Mathf.Clamp((int)(v * H), 0, H - 1);
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int xx = Mathf.Clamp(x + dx, 0, W - 1), yy = Mathf.Clamp(y + dy, 0, H - 1);
                    if (m[yy * W + xx].r > 8) return true;
                }
            return false;
        }

        // the mask without the shader: each unit an ellipse round its bounds
        static Color32[] Outlines(List<(Rect r, float h)> outlines)
        {
            var m = new Color32[W * H];
            foreach (var (r, h) in outlines)
            {
                var col = new Color32((byte)(h * 255f), 0, 0, 255);
                int x0 = Mathf.Max(0, (int)(r.xMin * W)), x1 = Mathf.Min(W - 1, (int)(r.xMax * W) + 1);
                int y0 = Mathf.Max(0, (int)(r.yMin * H)), y1 = Mathf.Min(H - 1, (int)(r.yMax * H) + 1);
                float cx = r.center.x * W, cy = r.center.y * H, rx = Mathf.Max(r.width * W * 0.5f, 0.7f), ry = Mathf.Max(r.height * H * 0.5f, 0.7f);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float ex = (x + 0.5f - cx) / rx, ey = (y + 0.5f - cy) / ry;
                        if (ex * ex + ey * ey <= 1f) m[y * W + x] = col;
                    }
            }
            return m;
        }

        // the renderers that give off heat: meshes, not particles, trails or lines
        static Renderer[] HeatRenderers(Unit u)
        {
            var list = new List<Renderer>();
            foreach (var r in u.GetComponentsInChildren<Renderer>(false))
                if (r is MeshRenderer || r is SkinnedMeshRenderer) list.Add(r);
            return list.ToArray();
        }

        // the weapon's optical seeker (the component whose knownPos is its aim point), or null for any other seeker
        static Component Seeker(Missile m)
        {
            foreach (var c in m.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c.GetType().Name != "OpticalSeeker") continue;
                var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                knownPos = knownPos ?? c.GetType().GetField("knownPos", bf);
                knownVel = knownVel ?? c.GetType().GetField("knownVel", bf);
                if (knownPos == null) { MiG29InstrumentsPlugin.Log.LogWarning("TV seeker: no knownPos on the optical seeker, point lock off"); return null; }
                return c;
            }
            return null;
        }

        // the seeker's aim point onto the locked point (a weapon launched with no target never moves it itself)
        static void Steer(Component seeker, GlobalPosition at)
        {
            knownPos.SetValue(seeker, at);
            knownVel?.SetValue(seeker, Vector3.zero);
        }

        static Missile FindNewWeapon(Aircraft ac, WeaponInfo wi)
        {
            Missile best = null; float bestD = 200f * 200f;
            foreach (var m in FindObjectsOfType<Missile>())
            {
                if (m == null || m.disabled || m.definition == null) continue;
                var name = m.definition.unitName ?? "";
                if (name != wi.weaponName && name != wi.shortName && !TvWeapons.Contains(name)) continue;
                float d = (m.transform.position - ac.transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = m; }
            }
            return best;
        }

        // The HUD marker: a box on screen where the TV seeker looks (the locked point or target, or what is under its crosshair), so
        // it can be found without looking down at the screen; amber and larger once locked or following a weapon.
        void OnGUI()
        {
            if (!Active || !AimValid || Event.current.type != EventType.Repaint) return;
            var view = Camera.main;
            if (view == null) return;
            var sp = view.WorldToScreenPoint(Aim);
            if (sp.z <= 0f) return;
            float x = sp.x, y = Screen.height - sp.y, h = (Locked ? 17f : 13f) * Mathf.Max(1f, Screen.height / 1080f), t = Mathf.Max(2f, Screen.height / 540f);
            var old = GUI.color;
            GUI.color = Locked ? new Color(1f, 0.75f, 0.24f, 0.9f) : new Color(0.47f, 1f, 0.55f, 0.85f);
            var tex = Texture2D.whiteTexture;
            GUI.DrawTexture(new Rect(x - h, y - h, 2f * h, t), tex); GUI.DrawTexture(new Rect(x - h, y + h - t, 2f * h, t), tex);
            GUI.DrawTexture(new Rect(x - h, y - h, t, 2f * h), tex); GUI.DrawTexture(new Rect(x + h - t, y - h, t, 2f * h), tex);
            GUI.color = old;
        }

        void OnDestroy()
        {
            if (cam != null) Destroy(cam.gameObject);
            if (rt != null) rt.Release();
            if (maskRt != null) maskRt.Release();
            if (heat != null) foreach (var mat in heat) if (mat != null) Destroy(mat);
        }
    }

    static partial class Pages
    {
        static readonly Color32 TvGreen = new Color32(120, 255, 140, 255), TvAmber = new Color32(255, 190, 60, 255);

        // the TV seeker page (TvSeeker): the grey picture, a crosshair, the lock box, field of view, range and mode
        public static void Tv(Canvas c, FlightState s)
        {
            int W = c.W, H = c.H;
            c.Fill(0, 0, W, H, Black);
            int size = Mathf.Min(W, H);
            int x0 = (W - size) / 2, y0 = (H - size) / 2;
            var f = TvSeeker.Frame;
            for (int y = 0; y < size; y++)
            {
                int fy = y * TvSeeker.H / size;
                for (int x = 0; x < size; x++)
                {
                    byte g = f[fy * TvSeeker.W + x * TvSeeker.W / size];
                    c.Plot(x0 + x, y0 + y, new Color32(g, g, g, 255));
                }
            }
            float cx = W / 2f, cy = H / 2f, gap = size * 0.06f, arm = size * 0.22f;
            var col = TvSeeker.Locked ? TvAmber : TvGreen;
            c.Line(new Vector2(cx - arm, cy), new Vector2(cx - gap, cy), col, 2); c.Line(new Vector2(cx + gap, cy), new Vector2(cx + arm, cy), col, 2);
            c.Line(new Vector2(cx, cy - arm), new Vector2(cx, cy - gap), col, 2); c.Line(new Vector2(cx, cy + gap), new Vector2(cx, cy + arm), col, 2);
            if (TvSeeker.Locked)
            {
                float b = size * 0.09f;
                c.Line(new Vector2(cx - b, cy - b), new Vector2(cx + b, cy - b), col, 2); c.Line(new Vector2(cx + b, cy - b), new Vector2(cx + b, cy + b), col, 2);
                c.Line(new Vector2(cx + b, cy + b), new Vector2(cx - b, cy + b), col, 2); c.Line(new Vector2(cx - b, cy + b), new Vector2(cx - b, cy - b), col, 2);
            }
            string look = TvSeeker.Mode == TvSeeker.Look.Tv ? "TV" : "IR";
            c.Text(x0 + 4, H - 18, look + (TvSeeker.Following ? " WPN" : (TvSeeker.Zoomed ? " NAR" : " WIDE")), TvGreen, 2);
            if (TvSeeker.Mode != TvSeeker.Look.Tv) c.Text(x0 + size / 2 - 18, H - 18, TvSeeker.Mode == TvSeeker.Look.IrWhite ? "WHT" : "BLK", TvGreen, 2);
            if (TvSeeker.Locked) c.Text(x0 + size - (TvSeeker.PointLocked ? 86 : 50), H - 18, TvSeeker.PointLocked ? "LOCK PT" : "LOCK", TvAmber, 2);
            c.Text(x0 + 4, 4, TvSeeker.RangeKm >= 0f ? $"R {TvSeeker.RangeKm:0.0}" : "R ---", TvGreen, 2);
            c.Text(x0 + size - 44, 4, $"{TvSeeker.FovDeg:0}", TvGreen, 2);
        }
    }
}
