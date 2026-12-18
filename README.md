# AR Strike: camera shooter prototype (step 1 of 5)

A Unity prototype of the AR laser-tag shooter. This first step runs on **one phone**:
the camera sees people, an on-device model finds them, and you shoot them with the
crosshair. Practice mode treats anyone in view as an opponent, which lets you test
detection, hit tests, weapons, effects and the 5-round match before multiplayer exists.

## What is in here

| Area | File | What it does |
|---|---|---|
| Detection | `Scripts/Detection/PersonDetector.cs` | Takes the AR camera image, runs YOLO (person class only) with Unity Inference Engine on the GPU, then maps the boxes to the screen. In the Editor it uses your webcam. |
| Tracking | `Scripts/Detection/PersonTracker.cs` | Gives each person a stable id and smooths the boxes, so the 60 fps HUD stays steady while the model runs about 20 times a second. |
| Hits | `Scripts/Combat/HitResolver.cs` | Checks whether the crosshair is on a person. The top of the box counts as a headshot (2x damage), and a small aim-assist margin is included. |
| Weapons | `Scripts/Combat/WeaponController.cs` | Rifle (automatic) and Pistol (semi-auto) with ammo, reload, weapon swap and crosshair bloom. |
| Match | `Scripts/Game/MatchManager.cs`, `Scoreboard.cs` | 5 rounds with countdowns and a round timer. The match goes to whoever wins the most rounds, with ties broken by eliminations and then damage. It also holds the 95% / 5% payout rule. `Scoreboard` uses no Unity code, so the game server can reuse it. |
| Practice targets | `Scripts/Game/LocalPracticeTargets.cs` | Gives each detected person 100 HP. In step 2 this gets swapped for a version that sends hits to the server. |
| HUD + VFX | `Scripts/UI/HudController.cs` | Big FIRE button on the right, a second FIRE on the left, Reload with a progress ring, Swap, ammo, health, round, timer, score and Pause. Effects include the crosshair (it turns red on target), hit markers (gold on headshots), sparks, tracer, muzzle flash, recoil shake, damage vignette, banners, kill feed, and target boxes with health bars. |
| SFX | `Scripts/FX/SfxPlayer.cs` | Shots, hits, headshot, elimination, reload, dry fire and countdown. Any slot without a clip gets a synthesised sound. Drop real clips into the slots to replace them. |
| Frame rate | `Scripts/Core/PerformanceGovernor.cs` | Aims for 60 fps and drops to a steady 30 fps on phones that can't hold 60. You can also choose Auto, 60 or 30 in the pause menu. |
| Wiring | `Scripts/Core/GameBootstrap.cs` | Creates and connects all of the above at startup. |
| Setup + CI build | `Editor/ArShooterSetup.cs` | Adds the **AR Shooter > Set Up Everything** menu, which sets player settings, turns on ARCore/ARKit and generates the scene. It also contains `BuildAndroid`, which the GitHub Actions build calls. |

The project uses no art assets: the HUD sprites and sounds are generated in code. Swap in real art and audio during step 3.

## Get an APK from GitHub Actions (no Unity install needed)

Every push to `main` builds an Android APK in the cloud with [GameCI](https://game.ci). The first build takes about 30-45 minutes, and later builds are faster because the Unity Library is cached.

**One-time setup: add your free Unity licence as repo secrets**

1. Install [Unity Hub](https://unity.com/download) on your PC and sign in with a free Unity account.
2. In Unity Hub, open **Preferences (or Settings) > Licenses > Add**, then choose **Get a free personal license**.
3. Find the licence file it created:
   - Windows: `C:\ProgramData\Unity\Unity_lic.ulf`
   - Mac: `/Library/Application Support/Unity/Unity_lic.ulf`
   - Linux: `~/.local/share/unity3d/Unity/Unity_lic.ulf`
4. On GitHub, open this repo's **Settings > Secrets and variables > Actions > New repository secret** and add three secrets:
   - `UNITY_LICENSE`: the entire contents of `Unity_lic.ulf` (open it in Notepad, select all, copy, paste)
   - `UNITY_EMAIL`: your Unity account email
   - `UNITY_PASSWORD`: your Unity account password
5. Open the **Actions** tab, pick **Android APK**, and click **Run workflow**. Pushing to `main` also starts it.

**Install the APK**: open the finished run and download **ARStrike-android-apk** under Artifacts. Unzip it,
copy `ARStrike.apk` to your Android phone, and open it. The first time, you need to allow "Install unknown apps" for your file manager.
The phone needs [Google Play Services for AR](https://play.google.com/store/apps/details?id=com.google.ar.core) (ARCore).

**What the workflow does** (`.github/workflows/android.yml`):
it exports the YOLO11n detection model to ONNX (the model is cached and not stored in the repo), restores the Unity Library cache,
then runs `ArShooterSetup.BuildAndroid`. That step applies the player settings, turns on ARCore, generates the scene and builds the APK.

## Run it locally in Unity (optional, for faster iteration)

1. Install **Unity 6000.3.8f1** (Unity 6.3 LTS) from Unity Hub with **Android Build Support**, and on a Mac, **iOS Build Support** too.
2. In Unity Hub, choose **Add > Add project from disk** and pick this repo folder. Unity creates the remaining project files on first open.
3. Get the model: run `pip install ultralytics` and then `yolo export model=yolo11n.pt format=onnx imgsz=640 opset=15`,
   and put `yolo11n.onnx` in `Assets/ArShooter/Models/`.
4. Run the menu **AR Shooter > Set Up Everything**, open `Assets/ArShooter/Scenes/Main.unity`, and press Play.
   Your webcam stands in for the AR camera. Keys: Space = fire, R = reload, Q = swap.
5. To build to a phone, plug in an Android phone and use **File > Build And Run**. On iOS, build, open the project in Xcode, set your signing team, and run it.

## Checking it works on a phone

- The bottom-left debug line shows the fps, the detection time, the number of people found, and the model status.
- Turn on target boxes in the pause menu. Red boxes should sit on people. If a box is mirrored, tick
  `flipHorizontal` / `flipVertical` on the PersonDetector while the game is playing, so you can see the effect.
- Typical detection time with yolo11n on the GPU is roughly 15–40 ms on mid-range phones. If fps drops,
  lower `maxInferencesPerSecond` or set `backend` to CPU on GPUs with weak compute support.

## Known limits and decisions for later steps

1. **Who did I hit?** The phone can tell that a person was hit, but not which player. Multiplayer (step 2) has to map a
   detection to a player. Options, in order of reliability: a coloured vest or armband per player (cheap and robust),
   a printed marker on the chest, or face/appearance matching captured in the lobby. I recommend vest colours for the
   first online version.
2. **Model licence.** Ultralytics YOLO models are AGPL-3.0, and Unity's sample code is GPL-3.0. That's fine for a prototype,
   but before a store release you'd either buy an Ultralytics licence or swap to an Apache-licensed detector
   (for example YOLOX or RT-DETR). Only the output parsing in `PersonDetector.Parse` would change.
3. **Safety.** This is a camera game that points at real people. Keep the "only with friends who agreed to play" message,
   and avoid realistic gun visuals in public builds, because the stores review this closely.
4. **Betting.** The payout rule in `Scoreboard.Payout` is only a preview. Real stakes come in step 4 through a Soroban
   escrow contract on Stellar testnet. Get legal advice before mainnet.

## Landing page

`site/index.html` is the game's landing page: one self-contained HTML file with a playable demo in the hero.
The **Landing page** workflow (`.github/workflows/pages.yml`) puts it on GitHub Pages at
https://abhishek-079.github.io/ar-strike/ whenever `site/` changes on `main`.
One-time setup: in **Settings > Pages**, set **Source** to **GitHub Actions**.
Changes under `site/` don't start the Android build.

## Roadmap

1. ✅ Free-play prototype (this)
2. Online rooms for 3–5 players, server-confirmed hits, and the 5-round match run by the server
3. Polish: real VFX, SFX, weapon models and UI art
4. Stellar wallet connect plus a testnet USDC escrow contract (95% to the winner, 5% to the game)
5. Security review and contract audit before mainnet

## Not yet verified

This code was written without a Unity Editor available. It was checked for syntax, and it compiles against the
Unity engine reference assemblies plus stand-ins for the AR Foundation and Inference Engine APIs. The first CI run is the
first real Unity compile. The first open in
Unity may still show small API mismatches with the exact package versions you install. The most likely spot is the
output slicing in `PersonDetector.Start`, and if that fails, the code falls back to the full model output.
