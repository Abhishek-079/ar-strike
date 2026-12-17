using System.Collections.Generic;
using ArShooter.Combat;
using ArShooter.Core;
using ArShooter.Detection;
using ArShooter.Game;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArShooter.UI
{
    /// <summary>
    /// Builds the whole landscape HUD from code and drives its visual effects:
    /// crosshair with bloom, hit markers, hit sparks, tracer, muzzle flash, recoil shake,
    /// damage vignette, banners, kill feed, target boxes with health bars, and menus.
    /// Reference resolution is 1920x1080; everything scales with screen height.
    /// </summary>
    public class HudController : MonoBehaviour
    {
        public PersonDetector detector;
        public HitResolver hitResolver;
        public WeaponController weapon;
        public MatchManager match;
        public LocalPracticeTargets targets;
        public PerformanceGovernor performance;

        static readonly Color Accent = new Color(0.2f, 0.9f, 1f);
        static readonly Color Danger = new Color(1f, 0.25f, 0.3f);
        static readonly Color Gold = new Color(1f, 0.82f, 0.2f);
        static readonly Vector2 C = new Vector2(0.5f, 0.5f);
        static readonly Vector2 GunMuzzle = new Vector2(0.74f, 0.2f); // where the (future) gun model's muzzle sits

        Canvas canvas;
        RectTransform root, shakeLayer, boxLayer, fxLayer;
        RawImage editorBackground;

        // Crosshair + feedback
        RectTransform[] crossBars = new RectTransform[4];
        Image[] crossImages = new Image[4];
        Image centreDot;
        RectTransform hitMarker;
        Image[] hitMarkerBars = new Image[4];
        float hitMarkerT = 1f;
        Color hitMarkerColor;
        Image muzzleFlash;
        float muzzleT = 1f;
        RectTransform tracer;
        Image tracerImg;
        float tracerT = 1f;
        Image damageVignette;
        float damageT = 1f;
        float shake;

        // Text
        Text ammoText, weaponText, roundText, timerText, scoreText, bannerText, debugText, healthText;
        Image healthFill, reloadRing;
        float bannerT = 10f;
        bool bannerSticky;
        readonly List<(Text text, float bornAt)> killFeed = new List<(Text, float)>();
        RectTransform killFeedRoot;

        // Panels
        GameObject startPanel, pausePanel, overPanel, inGameControls;
        Text overText, fpsToggleLabel, boxesToggleLabel;
        bool showBoxes = true;

        // Pools
        readonly List<TargetBox> boxes = new List<TargetBox>();
        readonly List<Spark> sparks = new List<Spark>();

        class TargetBox
        {
            public RectTransform root;
            public Image[] edges = new Image[4];
            public Image hpBack, hpFill;
        }

        class Spark
        {
            public RectTransform rt;
            public Image img;
            public Vector2 velocity;
            public float life, age;
        }

        float Scale => canvas != null ? canvas.scaleFactor : 1f;

        void Awake()
        {
            Build();
        }

        void OnEnable()
        {
            GameEvents.ShotFired += OnShot;
            GameEvents.TargetHit += OnHit;
            GameEvents.TargetEliminated += OnEliminated;
            GameEvents.AmmoChanged += OnAmmo;
            GameEvents.WeaponChanged += OnWeapon;
            GameEvents.LocalHealthChanged += OnHealth;
            GameEvents.Banner += OnBanner;
            GameEvents.DryFire += OnDry;
            if (match != null) match.StateChanged += OnMatchState;
        }

        void OnDisable()
        {
            GameEvents.ShotFired -= OnShot;
            GameEvents.TargetHit -= OnHit;
            GameEvents.TargetEliminated -= OnEliminated;
            GameEvents.AmmoChanged -= OnAmmo;
            GameEvents.WeaponChanged -= OnWeapon;
            GameEvents.LocalHealthChanged -= OnHealth;
            GameEvents.Banner -= OnBanner;
            GameEvents.DryFire -= OnDry;
            if (match != null) match.StateChanged -= OnMatchState;
        }

        // ------------------------------------------------------------------ build

        void Build()
        {
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
                es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
                es.AddComponent<StandaloneInputModule>();
#endif
            }

            var canvasGo = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            root = Ui.Stretch(canvasGo.transform, "Root");

#if UNITY_EDITOR
            editorBackground = Ui.Stretch(root, "EditorWebcam").gameObject.AddComponent<RawImage>();
            editorBackground.raycastTarget = false;
            editorBackground.color = Color.white;
#endif
            boxLayer = Ui.Stretch(root, "TargetBoxes");
            fxLayer = Ui.Stretch(root, "FX");
            shakeLayer = Ui.Stretch(root, "ShakeLayer");

            damageVignette = Ui.Stretch(root, "DamageVignette").gameObject.AddComponent<Image>();
            damageVignette.sprite = SpriteFactory.Vignette;
            damageVignette.color = new Color(Danger.r, Danger.g, Danger.b, 0f);
            damageVignette.raycastTarget = false;

            BuildCrosshair();
            BuildFx();
            BuildTopBar();
            BuildControls();
            BuildPanels();

            bannerText = Ui.Text(root, "Banner", new Vector2(0.5f, 0.68f), Vector2.zero, new Vector2(1200, 300), "", 110, TextAnchor.MiddleCenter, Color.white);
            debugText = Ui.Text(root, "Debug", new Vector2(0f, 0f), new Vector2(330, 40), new Vector2(620, 60), "", 24, TextAnchor.LowerLeft, new Color(1, 1, 1, 0.7f));
        }

        void BuildCrosshair()
        {
            var ch = Ui.Rect(root, "Crosshair", C, Vector2.zero, new Vector2(200, 200));
            Vector2[] dirs = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
            for (int i = 0; i < 4; i++)
            {
                bool vertical = i < 2;
                crossImages[i] = Ui.Image(ch, "Bar" + i, C, Vector2.zero, vertical ? new Vector2(5, 26) : new Vector2(26, 5), Color.white);
                crossImages[i].gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.6f);
                crossBars[i] = crossImages[i].rectTransform;
            }
            centreDot = Ui.Image(ch, "Dot", C, Vector2.zero, new Vector2(7, 7), Color.white, SpriteFactory.Circle);

            hitMarker = Ui.Rect(root, "HitMarker", C, Vector2.zero, new Vector2(80, 80));
            for (int i = 0; i < 4; i++)
            {
                float a = 45f + 90f * i;
                var dir = Quaternion.Euler(0, 0, a) * Vector3.up;
                hitMarkerBars[i] = Ui.Image(hitMarker, "X" + i, C, (Vector2)dir * 26f, new Vector2(5, 22), Color.white);
                hitMarkerBars[i].rectTransform.localRotation = Quaternion.Euler(0, 0, a);
            }
            hitMarker.gameObject.SetActive(false);
        }

        void BuildFx()
        {
            muzzleFlash = Ui.Image(fxLayer, "MuzzleFlash", GunMuzzle, Vector2.zero, new Vector2(260, 260), new Color(1f, 0.85f, 0.45f, 0f), SpriteFactory.SoftCircle);
            tracerImg = Ui.Image(fxLayer, "Tracer", new Vector2(0, 0), Vector2.zero, new Vector2(10, 6), new Color(1f, 0.95f, 0.7f, 0f));
            tracer = tracerImg.rectTransform;
            tracer.pivot = new Vector2(0f, 0.5f);
        }

        void BuildTopBar()
        {
            // Health, top-left
            var hp = Ui.Rect(shakeLayer, "Health", new Vector2(0, 1), new Vector2(240, -60), new Vector2(380, 40));
            Ui.Image(hp, "Back", C, Vector2.zero, new Vector2(380, 26), new Color(0, 0, 0, 0.5f));
            healthFill = Ui.Image(hp, "Fill", new Vector2(0, 0.5f), new Vector2(188, 0), new Vector2(372, 18), new Color(0.3f, 1f, 0.5f));
            healthFill.rectTransform.pivot = new Vector2(0, 0.5f);
            healthFill.rectTransform.anchoredPosition = new Vector2(4, 0);
            healthText = Ui.Text(hp, "Text", new Vector2(0, 0.5f), new Vector2(40, -40), new Vector2(200, 40), "100 HP", 28, TextAnchor.MiddleLeft);

            // Round info, top-centre
            roundText = Ui.Text(root, "Round", new Vector2(0.5f, 1), new Vector2(0, -45), new Vector2(500, 50), "PRACTICE", 34);
            timerText = Ui.Text(root, "Timer", new Vector2(0.5f, 1), new Vector2(0, -100), new Vector2(300, 70), "", 60, TextAnchor.MiddleCenter, Accent);
            scoreText = Ui.Text(root, "Score", new Vector2(0.5f, 1), new Vector2(0, -155), new Vector2(600, 40), "", 30);

            killFeedRoot = Ui.Rect(root, "KillFeed", new Vector2(1, 1), new Vector2(-300, -150), new Vector2(520, 200));
        }

        void BuildControls()
        {
            inGameControls = Ui.Stretch(shakeLayer, "Controls").gameObject;
            var t = inGameControls.transform;

            // Main fire button, right thumb
            var fire = Ui.RoundButton(t, "Fire", new Vector2(1, 0), new Vector2(-230, 270), 250, new Color(0.9f, 0.15f, 0.2f, 0.55f), "FIRE", 44);
            fire.Pressed += () => weapon.SetTrigger(true);
            fire.Released += () => weapon.SetTrigger(false);

            // Secondary fire, left thumb (standard on mobile shooters so you can fire while aiming with the phone)
            var leftFire = Ui.RoundButton(t, "FireLeft", new Vector2(0, 0), new Vector2(170, 270), 160, new Color(0.9f, 0.15f, 0.2f, 0.4f), "FIRE", 30);
            leftFire.Pressed += () => weapon.SetTrigger(true);
            leftFire.Released += () => weapon.SetTrigger(false);

            var reload = Ui.RoundButton(t, "Reload", new Vector2(1, 0), new Vector2(-440, 150), 130, new Color(0.1f, 0.12f, 0.16f, 0.6f), "R", 46);
            reload.Pressed += () => weapon.Reload();
            reloadRing = Ui.Image(reload.transform, "Progress", C, Vector2.zero, new Vector2(130, 130), Accent, SpriteFactory.Ring);
            reloadRing.type = Image.Type.Filled;
            reloadRing.fillMethod = Image.FillMethod.Radial360;
            reloadRing.fillAmount = 0f;

            var swap = Ui.RoundButton(t, "Swap", new Vector2(1, 0), new Vector2(-440, 330), 110, new Color(0.1f, 0.12f, 0.16f, 0.6f), "SWAP", 28);
            swap.Pressed += () => weapon.NextWeapon();

            ammoText = Ui.Text(t, "Ammo", new Vector2(1, 0), new Vector2(-230, 80), new Vector2(360, 70), "30 / 30", 56);
            weaponText = Ui.Text(t, "Weapon", new Vector2(1, 0), new Vector2(-230, 430), new Vector2(360, 40), "RIFLE", 28, TextAnchor.MiddleCenter, Accent);

            var pause = Ui.RoundButton(root, "Pause", new Vector2(1, 1), new Vector2(-70, -60), 84, new Color(0.1f, 0.12f, 0.16f, 0.6f), "II", 34);
            pause.Pressed += () => SetPaused(true);
            inGameControls.SetActive(false);
        }

        void BuildPanels()
        {
            startPanel = Panel("StartPanel");
            Ui.Text(startPanel.transform, "Title", C, new Vector2(0, 250), new Vector2(1400, 140), "AR STRIKE", 120, TextAnchor.MiddleCenter, Accent);
            Ui.Text(startPanel.transform, "Sub", C, new Vector2(0, 150), new Vector2(1400, 60), "Practice mode  •  5 rounds  •  anyone in view is a target", 34);
            Ui.TextButton(startPanel.transform, "Play", C, new Vector2(0, -10), new Vector2(520, 110), "START PRACTICE", () => StartMatch());
            Ui.Text(startPanel.transform, "Tip", C, new Vector2(0, -170), new Vector2(1500, 120),
                "Point the crosshair at a person and hold FIRE. Top of the body = headshot (2x).\nOnly play laser-tag style with friends who agreed to play.", 28);

            pausePanel = Panel("PausePanel");
            Ui.Text(pausePanel.transform, "Title", C, new Vector2(0, 260), new Vector2(800, 120), "PAUSED", 90);
            Ui.TextButton(pausePanel.transform, "Resume", C, new Vector2(0, 110), new Vector2(520, 100), "RESUME", () => SetPaused(false));
            var boxesBtn = Ui.TextButton(pausePanel.transform, "Boxes", C, new Vector2(0, -10), new Vector2(520, 100), "", () => { showBoxes = !showBoxes; RefreshToggles(); });
            boxesToggleLabel = boxesBtn.GetComponentInChildren<Text>();
            var fpsBtn = Ui.TextButton(pausePanel.transform, "Fps", C, new Vector2(0, -130), new Vector2(520, 100), "", () => { performance?.CycleMode(); RefreshToggles(); });
            fpsToggleLabel = fpsBtn.GetComponentInChildren<Text>();
            Ui.TextButton(pausePanel.transform, "Restart", C, new Vector2(0, -250), new Vector2(520, 100), "RESTART MATCH", () => { SetPaused(false); StartMatch(); });
            pausePanel.SetActive(false);
            RefreshToggles();

            overPanel = Panel("MatchOverPanel");
            overText = Ui.Text(overPanel.transform, "Result", C, new Vector2(0, 120), new Vector2(1500, 400), "", 44);
            Ui.TextButton(overPanel.transform, "Again", C, new Vector2(0, -220), new Vector2(520, 110), "PLAY AGAIN", () => StartMatch());
            overPanel.SetActive(false);
        }

        GameObject Panel(string name)
        {
            var img = Ui.Stretch(root, name).gameObject.AddComponent<Image>();
            img.color = new Color(0.02f, 0.03f, 0.06f, 0.72f);
            img.raycastTarget = true;
            return img.gameObject;
        }

        void RefreshToggles()
        {
            if (boxesToggleLabel != null) boxesToggleLabel.text = showBoxes ? "TARGET BOXES: ON" : "TARGET BOXES: OFF";
            if (fpsToggleLabel != null) fpsToggleLabel.text = performance != null ? "FPS: " + performance.ModeLabel : "FPS: 60";
        }

        void StartMatch()
        {
            startPanel.SetActive(false);
            overPanel.SetActive(false);
            inGameControls.SetActive(true);
            bannerSticky = false;
            match.StartPracticeMatch();
        }

        void SetPaused(bool paused)
        {
            Time.timeScale = paused ? 0f : 1f;
            pausePanel.SetActive(paused);
            weapon.SetTrigger(false);
        }

        // ------------------------------------------------------------------ events

        void OnShot(ShotResult r)
        {
            muzzleT = 0f;
            muzzleFlash.rectTransform.localRotation = Quaternion.Euler(0, 0, Random.Range(0f, 360f));
            muzzleFlash.rectTransform.localScale = Vector3.one * Random.Range(0.8f, 1.2f);
            shake = Mathf.Min(shake + 7f, 18f);

            // Tracer from the muzzle to where the shot landed.
            Vector2 from = new Vector2(GunMuzzle.x * Screen.width, GunMuzzle.y * Screen.height) / Scale;
            Vector2 to = r.screenPoint / Scale;
            Vector2 d = to - from;
            tracer.anchoredPosition = from;
            tracer.sizeDelta = new Vector2(d.magnitude, 5f);
            tracer.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            tracerT = 0f;

            if (!r.hit) SpawnSparks(r.screenPoint, 4, new Color(1f, 1f, 1f, 0.6f), 260f);
        }

        void OnHit(ShotResult r)
        {
            ShowHitMarker(r.headshot ? Gold : Color.white, r.headshot ? 1.35f : 1f);
            SpawnSparks(r.screenPoint, r.headshot ? 14 : 9, r.headshot ? Gold : Danger, r.headshot ? 520f : 400f);
        }

        void OnEliminated(string name)
        {
            ShowHitMarker(Danger, 1.6f);
            AddKillFeed($"YOU  x  {name}");
            OnBanner("ELIMINATED");
        }

        void OnDry() => OnBanner("RELOAD!");

        void OnAmmo(int inMag, int size)
        {
            ammoText.text = $"{inMag} <size=34>/ {size}</size>";
            ammoText.supportRichText = true;
            ammoText.color = inMag == 0 ? Danger : inMag <= size / 4 ? Gold : Color.white;
        }

        void OnWeapon(string name) => weaponText.text = name.ToUpperInvariant();

        float lastHp = 100f;
        void OnHealth(float hp, float max)
        {
            if (hp < lastHp) damageT = 0f;
            lastHp = hp;
            healthFill.rectTransform.sizeDelta = new Vector2(372f * Mathf.Clamp01(hp / max), 18f);
            healthFill.color = hp / max > 0.5f ? new Color(0.3f, 1f, 0.5f) : hp / max > 0.25f ? Gold : Danger;
            healthText.text = $"{Mathf.CeilToInt(hp)} HP";
        }

        void OnBanner(string text)
        {
            bannerText.text = text;
            bannerT = 0f;
        }

        void OnMatchState(MatchState s)
        {
            if (s != MatchState.MatchOver) return;
            bannerSticky = false;
            inGameControls.SetActive(false);
            var b = match.Board;
            var you = b.Get(MatchManager.LocalId);
            var opp = b.Get(MatchManager.FieldId);
            var (pot, payout, house) = Scoreboard.Payout(10m, 4);
            overText.text =
                $"<size=110><color=#{ColorUtility.ToHtmlStringRGB(match.LastResult == "VICTORY" ? Gold : Danger)}>{match.LastResult}</color></size>\n" +
                $"Rounds  {you.roundWins} - {opp.roundWins}     Eliminations {you.eliminations}     Damage {you.damage}\n" +
                $"<size=28><color=#9AA4B2>Payout rule preview (testnet, 4 players x 10 USDC): pot {pot}, winner gets {payout}, game fee {house}</color></size>";
            overText.supportRichText = true;
            overPanel.SetActive(true);
        }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Vector2 centre = new Vector2(Screen.width, Screen.height) * 0.5f;

            // Crosshair: bloom from the weapon, red when on a person.
            bool onTarget = hitResolver != null && hitResolver.IsOnTarget(centre);
            float gap = 14f + (weapon != null ? weapon.Bloom : 0f);
            Color cc = onTarget ? Danger : Color.white;
            crossBars[0].anchoredPosition = new Vector2(0, gap + 13);
            crossBars[1].anchoredPosition = new Vector2(0, -gap - 13);
            crossBars[2].anchoredPosition = new Vector2(-gap - 13, 0);
            crossBars[3].anchoredPosition = new Vector2(gap + 13, 0);
            for (int i = 0; i < 4; i++) crossImages[i].color = cc;
            centreDot.color = cc;

            // Hit marker
            if (hitMarkerT < 1f)
            {
                hitMarkerT += dt / 0.22f;
                float a = 1f - hitMarkerT;
                foreach (var bar in hitMarkerBars) bar.color = new Color(hitMarkerColor.r, hitMarkerColor.g, hitMarkerColor.b, a);
                if (hitMarkerT >= 1f) hitMarker.gameObject.SetActive(false);
            }

            // Muzzle flash + tracer
            muzzleT += dt / 0.06f;
            var mc = muzzleFlash.color; mc.a = Mathf.Clamp01(1f - muzzleT) * 0.95f; muzzleFlash.color = mc;
            tracerT += dt / 0.07f;
            var tc = tracerImg.color; tc.a = Mathf.Clamp01(1f - tracerT) * 0.8f; tracerImg.color = tc;

            // Recoil shake on the control layer
            shake = Mathf.MoveTowards(shake, 0f, 90f * dt);
            shakeLayer.anchoredPosition = Random.insideUnitCircle * shake * 0.35f;

            // Damage vignette
            damageT += dt / 0.6f;
            var vc = damageVignette.color; vc.a = Mathf.Clamp01(1f - damageT) * 0.7f; damageVignette.color = vc;

            // Banner pop + fade
            bannerT += dt;
            float pop = bannerT < 0.15f ? Mathf.Lerp(1.4f, 1f, bannerT / 0.15f) : 1f;
            bannerText.rectTransform.localScale = Vector3.one * pop;
            float bannerAlpha = bannerSticky ? 1f : Mathf.Clamp01(1.6f - bannerT);
            bannerText.color = new Color(1, 1, 1, bannerAlpha);

            // Reload ring
            reloadRing.fillAmount = weapon != null && weapon.IsReloading ? weapon.ReloadProgress : 0f;

            UpdateTopBar();
            UpdateKillFeed();
            UpdateSparks(dt);
            UpdateBoxes();
            UpdateEditorBackground();
            UpdateDebug();
        }

        void UpdateTopBar()
        {
            if (match == null || match.Board == null) return;
            roundText.text = $"ROUND {Mathf.Clamp(match.CurrentRound, 1, match.rounds)} / {match.rounds}";
            int secs = Mathf.CeilToInt(match.TimeLeft);
            timerText.text = match.IsLive ? $"{secs / 60}:{secs % 60:00}" : "";
            timerText.color = match.IsLive && secs <= 10 ? Danger : Accent;
            var you = match.Board.Get(MatchManager.LocalId);
            var opp = match.Board.Get(MatchManager.FieldId);
            scoreText.text = $"YOU  {you.roundWins}  :  {opp.roundWins}  OPP";
        }

        void UpdateBoxes()
        {
            int used = 0;
            if (showBoxes && detector != null)
            {
                foreach (var d in detector.Detections)
                {
                    var box = GetBox(used++);
                    Rect r = d.screenRect;
                    box.root.anchoredPosition = r.position / Scale;
                    box.root.sizeDelta = r.size / Scale;

                    bool dead = targets != null && targets.IsEliminated(d.trackId);
                    float hp01 = targets != null ? targets.GetHealth(d.trackId) / (float)targets.maxHealth : 1f;
                    Color col = dead ? new Color(0.5f, 0.5f, 0.5f, 0.5f) : new Color(Danger.r, Danger.g, Danger.b, 0.75f);
                    foreach (var e in box.edges) e.color = col;
                    box.hpFill.rectTransform.sizeDelta = new Vector2(Mathf.Max(0f, (box.root.sizeDelta.x - 4f) * hp01), 8f);
                    box.hpFill.color = hp01 > 0.5f ? new Color(0.3f, 1f, 0.5f) : hp01 > 0.25f ? Gold : Danger;
                    box.root.gameObject.SetActive(true);
                }
            }
            for (int i = used; i < boxes.Count; i++) boxes[i].root.gameObject.SetActive(false);
        }

        TargetBox GetBox(int i)
        {
            while (boxes.Count <= i)
            {
                var b = new TargetBox();
                b.root = Ui.Rect(boxLayer, "Box", Vector2.zero, Vector2.zero, Vector2.one);
                b.root.pivot = Vector2.zero;
                // 4 edges anchored to the sides of the box
                (Vector2 min, Vector2 max, Vector2 size)[] e =
                {
                    (new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 3)),
                    (new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 3)),
                    (new Vector2(0, 0), new Vector2(0, 1), new Vector2(3, 0)),
                    (new Vector2(1, 0), new Vector2(1, 1), new Vector2(3, 0)),
                };
                for (int k = 0; k < 4; k++)
                {
                    var img = Ui.Image(b.root, "Edge" + k, Vector2.zero, Vector2.zero, Vector2.zero, Danger);
                    var rt = img.rectTransform;
                    rt.anchorMin = e[k].min; rt.anchorMax = e[k].max;
                    rt.sizeDelta = e[k].size; rt.anchoredPosition = Vector2.zero;
                    b.edges[k] = img;
                }
                b.hpBack = Ui.Image(b.root, "HpBack", new Vector2(0, 1), Vector2.zero, new Vector2(0, 12), new Color(0, 0, 0, 0.6f));
                var hb = b.hpBack.rectTransform; hb.anchorMax = new Vector2(1, 1); hb.pivot = new Vector2(0.5f, 0); hb.anchoredPosition = new Vector2(0, 8);
                b.hpFill = Ui.Image(b.hpBack.transform, "HpFill", new Vector2(0, 0.5f), new Vector2(2, 0), new Vector2(10, 8), Color.green);
                b.hpFill.rectTransform.pivot = new Vector2(0, 0.5f);
                boxes.Add(b);
            }
            return boxes[i];
        }

        void ShowHitMarker(Color color, float size)
        {
            hitMarkerColor = color;
            hitMarkerT = 0f;
            hitMarker.localScale = Vector3.one * size;
            hitMarker.gameObject.SetActive(true);
        }

        void SpawnSparks(Vector2 screenPoint, int count, Color color, float speed)
        {
            for (int i = 0; i < count; i++)
            {
                Spark s = null;
                foreach (var p in sparks) if (p.age >= p.life) { s = p; break; }
                if (s == null)
                {
                    s = new Spark();
                    s.img = Ui.Image(fxLayer, "Spark", Vector2.zero, Vector2.zero, new Vector2(10, 10), color, SpriteFactory.SoftCircle);
                    s.rt = s.img.rectTransform;
                    sparks.Add(s);
                }
                s.rt.anchoredPosition = screenPoint / Scale;
                s.velocity = Random.insideUnitCircle.normalized * speed * Random.Range(0.4f, 1f);
                s.life = Random.Range(0.2f, 0.4f);
                s.age = 0f;
                s.img.color = color;
                s.rt.localScale = Vector3.one * Random.Range(0.8f, 2f);
                s.rt.gameObject.SetActive(true);
            }
        }

        void UpdateSparks(float dt)
        {
            foreach (var s in sparks)
            {
                if (s.age >= s.life) { if (s.rt.gameObject.activeSelf) s.rt.gameObject.SetActive(false); continue; }
                s.age += dt;
                s.velocity *= 1f - 4f * dt;
                s.velocity += Vector2.down * 600f * dt;
                s.rt.anchoredPosition += s.velocity * dt;
                var c = s.img.color; c.a = 1f - s.age / s.life; s.img.color = c;
            }
        }

        void AddKillFeed(string line)
        {
            var t = Ui.Text(killFeedRoot, "Kill", new Vector2(1, 1), Vector2.zero, new Vector2(520, 40), line, 28, TextAnchor.MiddleRight);
            t.rectTransform.pivot = new Vector2(1, 1);
            killFeed.Insert(0, (t, Time.unscaledTime));
            while (killFeed.Count > 4) { Destroy(killFeed[^1].text.gameObject); killFeed.RemoveAt(killFeed.Count - 1); }
        }

        void UpdateKillFeed()
        {
            for (int i = killFeed.Count - 1; i >= 0; i--)
            {
                var (text, born) = killFeed[i];
                float age = Time.unscaledTime - born;
                if (age > 5f) { Destroy(text.gameObject); killFeed.RemoveAt(i); continue; }
                text.rectTransform.anchoredPosition = new Vector2(0, -i * 44f);
                text.color = new Color(1, 1, 1, Mathf.Clamp01(5f - age));
            }
        }

        void UpdateEditorBackground()
        {
            if (editorBackground == null) return;
            var cam = detector != null ? detector.EditorWebcam : null;
            editorBackground.enabled = cam != null;
            if (cam == null || cam.width < 16) return;
            editorBackground.texture = cam;
            // Aspect fill, same mapping the detector uses for boxes.
            float sw = Screen.width, sh = Screen.height;
            float s = Mathf.Max(sw / cam.width, sh / cam.height);
            var rt = editorBackground.rectTransform;
            rt.anchorMin = rt.anchorMax = C;
            rt.sizeDelta = new Vector2(cam.width * s, cam.height * s) / Scale;
            rt.anchoredPosition = Vector2.zero;
        }

        void UpdateDebug()
        {
            if (detector == null) return;
            float fps = performance != null ? performance.SmoothedFps : 1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime);
            debugText.text = $"{fps:0} fps  •  detect {detector.LastInferenceMs:0} ms  •  people {detector.Detections.Count}  •  {detector.Status}";
        }
    }
}
