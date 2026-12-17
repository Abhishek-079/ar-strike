using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ArShooter.Detection
{
    /// <summary>A person found in the camera view, in Unity screen pixels (origin bottom-left).</summary>
    public struct PersonDetection
    {
        public int trackId;
        public Rect screenRect;
        public float score;
    }

    /// <summary>
    /// Runs a YOLO (v8 / v11, COCO) model on the AR camera image with Unity Inference Engine
    /// and publishes the people it finds in screen space. Only COCO class 0 ("person") is used.
    ///
    /// Pipeline per inference:
    ///   AR CPU image -> RGBA (downscaled) -> letterboxed 640x640 CHW float tensor
    ///   -> YOLO -> rows [cx, cy, w, h, personScore] -> NMS -> screen rects -> tracker.
    ///
    /// The app is locked to landscape, where the camera image and the screen share orientation
    /// on both ARCore and ARKit. If boxes come out mirrored on a device, flip the toggles below
    /// with the debug overlay turned on.
    /// </summary>
    public class PersonDetector : MonoBehaviour
    {
        [Header("Model")]
        public ModelAsset modelAsset;
        public BackendType backend = BackendType.GPUCompute;
        [Tooltip("Square input size the model was exported with.")]
        public int inputSize = 640;

        [Header("Detection")]
        [Range(0.1f, 0.95f)] public float scoreThreshold = 0.45f;
        [Range(0.1f, 0.95f)] public float iouThreshold = 0.5f;
        [Tooltip("Caps how often the model runs. Lower it on slow phones to protect frame rate.")]
        public float maxInferencesPerSecond = 20f;
        [Tooltip("Ignore boxes smaller than this fraction of screen height (far away / noise).")]
        [Range(0f, 0.5f)] public float minBoxHeight = 0.08f;

        [Header("Orientation fixes")]
        public bool flipHorizontal;
        public bool flipVertical;

        [Header("Sources")]
        public ARCameraManager cameraManager;
        [Tooltip("In the Editor there is no AR camera; use the computer's webcam instead.")]
        public bool useWebcamInEditor = true;

        public IReadOnlyList<PersonDetection> Detections => tracker.Smoothed;
        public float LastInferenceMs { get; private set; }
        public bool IsReady => worker != null;
        public WebCamTexture EditorWebcam => webcam;
        public string Status { get; private set; } = "Starting";

        Worker worker;
        Tensor<float> inputTensor;
        float[] inputData;
        NativeArray<byte> rgbaNative;
        byte[] rgba;
        Color32[] webcamPixels;
        WebCamTexture webcam;

        bool busy;
        float nextAllowedTime;

        // Letterbox layout of the current frame inside the square tensor.
        int contentW, contentH, padX, padY;
        int lastContentW = -1, lastContentH = -1;
        Vector2 sourceAspectSize = new Vector2(16, 9);

        readonly List<Candidate> candidates = new List<Candidate>(64);
        readonly List<Candidate> kept = new List<Candidate>(16);
        readonly PersonTracker tracker = new PersonTracker();

        struct Candidate
        {
            public float x0, y0, x1, y1; // normalized image coords, y down
            public float score;
        }

        void Start()
        {
            if (modelAsset == null)
            {
                Status = "No model assigned. Put yolo11n.onnx in Assets/ArShooter/Models.";
                Debug.LogWarning("[PersonDetector] " + Status);
                return;
            }

            var model = ModelLoader.Load(modelAsset);
            Model runModel = model;
            try
            {
                // Keep only box rows + the person score row on the GPU so the readback is
                // 5 x N floats instead of 84 x N.
                var graph = new FunctionalGraph();
                var inputs = graph.AddInputs(model);
                var raw = Functional.Forward(model, inputs)[0]; // (1, 84, N)
                var personRows = raw[0, 0..5, ..];               // (5, N)
                runModel = graph.Compile(personRows);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PersonDetector] Could not slice model output, using full output. " + e.Message);
                runModel = model;
            }

            worker = new Worker(runModel, backend);
            inputTensor = new Tensor<float>(new TensorShape(1, 3, inputSize, inputSize));
            inputData = new float[3 * inputSize * inputSize];
            Status = "Ready";

#if UNITY_EDITOR
            if (useWebcamInEditor && WebCamTexture.devices.Length > 0)
            {
                webcam = new WebCamTexture(1280, 720, 30);
                webcam.Play();
            }
#endif
        }

        void OnEnable()
        {
            if (cameraManager != null) cameraManager.frameReceived += OnCameraFrame;
        }

        void OnDisable()
        {
            if (cameraManager != null) cameraManager.frameReceived -= OnCameraFrame;
        }

        void OnDestroy()
        {
            worker?.Dispose();
            inputTensor?.Dispose();
            if (rgbaNative.IsCreated) rgbaNative.Dispose();
            if (webcam != null) webcam.Stop();
        }

        void Update()
        {
            tracker.Tick(Time.deltaTime);

            // Editor webcam path (AR camera frames never arrive in the Editor).
            if (webcam != null && webcam.isPlaying && webcam.didUpdateThisFrame && CanRun())
            {
                PrepareFromWebcam();
                RunInference();
            }
        }

        bool CanRun() => worker != null && !busy && Time.unscaledTime >= nextAllowedTime;

        void OnCameraFrame(ARCameraFrameEventArgs args)
        {
            if (!CanRun()) return;
            if (!cameraManager.TryAcquireLatestCpuImage(out XRCpuImage image)) return;
            using (image)
            {
                PrepareFromCpuImage(image);
            }
            RunInference();
        }

        // ---------- Input preparation ----------

        void ComputeLetterbox(int srcW, int srcH)
        {
            float scale = (float)inputSize / Mathf.Max(srcW, srcH);
            contentW = Mathf.Max(2, Mathf.RoundToInt(srcW * scale) & ~1);
            contentH = Mathf.Max(2, Mathf.RoundToInt(srcH * scale) & ~1);
            padX = (inputSize - contentW) / 2;
            padY = (inputSize - contentH) / 2;
            sourceAspectSize = new Vector2(srcW, srcH);

            if (contentW != lastContentW || contentH != lastContentH)
            {
                // YOLO letterbox grey (114/255) in the padding. Content gets overwritten every frame.
                Array.Fill(inputData, 114f / 255f);
                lastContentW = contentW;
                lastContentH = contentH;
            }
        }

        void PrepareFromCpuImage(XRCpuImage image)
        {
            ComputeLetterbox(image.width, image.height);

            var conversion = new XRCpuImage.ConversionParams(image, TextureFormat.RGBA32, XRCpuImage.Transformation.None)
            {
                outputDimensions = new Vector2Int(contentW, contentH)
            };
            int size = image.GetConvertedDataSize(conversion);
            if (!rgbaNative.IsCreated || rgbaNative.Length != size)
            {
                if (rgbaNative.IsCreated) rgbaNative.Dispose();
                rgbaNative = new NativeArray<byte>(size, Allocator.Persistent);
                rgba = new byte[size];
            }
            image.Convert(conversion, rgbaNative);
            rgbaNative.CopyTo(rgba);

            // XRCpuImage rows run top to bottom, which matches the tensor layout.
            int plane = inputSize * inputSize;
            const float inv = 1f / 255f;
            for (int y = 0; y < contentH; y++)
            {
                int src = y * contentW * 4;
                int dst = (y + padY) * inputSize + padX;
                for (int x = 0; x < contentW; x++, src += 4, dst++)
                {
                    inputData[dst] = rgba[src] * inv;
                    inputData[plane + dst] = rgba[src + 1] * inv;
                    inputData[2 * plane + dst] = rgba[src + 2] * inv;
                }
            }
        }

        void PrepareFromWebcam()
        {
            int w = webcam.width, h = webcam.height;
            if (w < 16 || h < 16) return;
            ComputeLetterbox(w, h);
            if (webcamPixels == null || webcamPixels.Length != w * h) webcamPixels = new Color32[w * h];
            webcam.GetPixels32(webcamPixels);

            // WebCamTexture rows run bottom to top; nearest-neighbour downscale while flipping.
            int plane = inputSize * inputSize;
            const float inv = 1f / 255f;
            for (int y = 0; y < contentH; y++)
            {
                int sy = h - 1 - (int)((y + 0.5f) * h / contentH);
                int dst = (y + padY) * inputSize + padX;
                for (int x = 0; x < contentW; x++, dst++)
                {
                    int sx = (int)((x + 0.5f) * w / contentW);
                    Color32 c = webcamPixels[sy * w + sx];
                    inputData[dst] = c.r * inv;
                    inputData[plane + dst] = c.g * inv;
                    inputData[2 * plane + dst] = c.b * inv;
                }
            }
        }

        // ---------- Inference ----------

        async void RunInference()
        {
            busy = true;
            nextAllowedTime = Time.unscaledTime + 1f / Mathf.Max(1f, maxInferencesPerSecond);
            float t0 = Time.realtimeSinceStartup;
            try
            {
                inputTensor.Upload(inputData);
                worker.Schedule(inputTensor);
                var output = worker.PeekOutput() as Tensor<float>;
                using var cpuOut = await output.ReadbackAndCloneAsync();
                if (this == null) return; // destroyed while waiting
                Parse(cpuOut);
                LastInferenceMs = (Time.realtimeSinceStartup - t0) * 1000f;
            }
            catch (Exception e)
            {
                Status = "Inference error: " + e.Message;
                Debug.LogException(e);
            }
            finally
            {
                busy = false;
            }
        }

        void Parse(Tensor<float> output)
        {
            var shape = output.shape;
            int rank = shape.rank;
            int channels = shape[rank - 2];
            int n = shape[rank - 1];
            if (channels < 5) return;

            float[] d = output.DownloadToArray();
            candidates.Clear();
            int scoreRow = 4 * n; // class 0 = person, right after cx, cy, w, h

            for (int i = 0; i < n; i++)
            {
                float score = d[scoreRow + i];
                if (score < scoreThreshold) continue;

                float cx = d[i], cy = d[n + i], bw = d[2 * n + i], bh = d[3 * n + i];
                var c = new Candidate
                {
                    x0 = (cx - bw * 0.5f - padX) / contentW,
                    x1 = (cx + bw * 0.5f - padX) / contentW,
                    y0 = (cy - bh * 0.5f - padY) / contentH,
                    y1 = (cy + bh * 0.5f - padY) / contentH,
                    score = score
                };
                if (c.y1 - c.y0 < minBoxHeight) continue;
                candidates.Add(c);
            }

            Nms(candidates, kept, iouThreshold);

            var rects = new List<(Rect, float)>(kept.Count);
            foreach (var k in kept) rects.Add((ImageToScreen(k), k.score));
            tracker.Update(rects);
        }

        static void Nms(List<Candidate> input, List<Candidate> output, float iouThreshold)
        {
            input.Sort((a, b) => b.score.CompareTo(a.score));
            output.Clear();
            foreach (var c in input)
            {
                bool suppressed = false;
                foreach (var k in output)
                {
                    if (Iou(c, k) > iouThreshold) { suppressed = true; break; }
                }
                if (!suppressed) output.Add(c);
                if (output.Count >= 8) break; // never more than a handful of players
            }
        }

        static float Iou(Candidate a, Candidate b)
        {
            float ix = Mathf.Max(0, Mathf.Min(a.x1, b.x1) - Mathf.Max(a.x0, b.x0));
            float iy = Mathf.Max(0, Mathf.Min(a.y1, b.y1) - Mathf.Max(a.y0, b.y0));
            float inter = ix * iy;
            float union = (a.x1 - a.x0) * (a.y1 - a.y0) + (b.x1 - b.x0) * (b.y1 - b.y0) - inter;
            return union <= 0 ? 0 : inter / union;
        }

        /// <summary>
        /// Maps normalized image coords (y down) to screen pixels, assuming the AR background
        /// fills the screen and crops the overflow evenly (how ARCore/ARKit draw it).
        /// </summary>
        Rect ImageToScreen(Candidate c)
        {
            float x0 = Mathf.Clamp01(c.x0), x1 = Mathf.Clamp01(c.x1);
            float y0 = Mathf.Clamp01(c.y0), y1 = Mathf.Clamp01(c.y1);
            if (flipHorizontal) { float t = 1 - x0; x0 = 1 - x1; x1 = t; }
            if (flipVertical) { float t = 1 - y0; y0 = 1 - y1; y1 = t; }

            float sw = Screen.width, sh = Screen.height;
            float scale = Mathf.Max(sw / sourceAspectSize.x, sh / sourceAspectSize.y);
            float dw = sourceAspectSize.x * scale, dh = sourceAspectSize.y * scale;
            float ox = (sw - dw) * 0.5f, oy = (sh - dh) * 0.5f;

            float left = ox + x0 * dw, right = ox + x1 * dw;
            float top = oy + y0 * dh, bottom = oy + y1 * dh; // y down
            return Rect.MinMaxRect(left, sh - bottom, right, sh - top);
        }
    }
}
