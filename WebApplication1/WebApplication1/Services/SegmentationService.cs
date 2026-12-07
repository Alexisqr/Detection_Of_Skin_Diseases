using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace WebApplication1.Services
{
    public record SegmentationResult(
        byte[] OverlayImage,
        byte[] CropImage,
        float Confidence,
        int X,
        int Y,
        int Width,
        int Height
    );

    public class SegmentationService : IDisposable
    {
        private readonly InferenceSession _session;

        private const int InputSize = 640;
        private const int MaskSize = 160;
        private const int MaskChannels = 32;

        private readonly float _confidenceThreshold;
        private readonly float _iouThreshold;

        public SegmentationService(
            IWebHostEnvironment env,
            IConfiguration config)
        {
            var modelFile = config["SegmentationModel:Model"]
                ?? "best.onnx";

            var modelPath = Path.Combine(
                env.ContentRootPath,
                "Model",
                modelFile
            );

            if (!File.Exists(modelPath))
                throw new FileNotFoundException(
                    $"Модель сегментації не знайдена: {modelPath}"
                );

            _confidenceThreshold = config.GetValue<float>(
                "SegmentationModel:ConfidenceThreshold", 0.25f);

            _iouThreshold = config.GetValue<float>(
                "SegmentationModel:IoUThreshold", 0.45f);

            _session = new InferenceSession(modelPath);

            Console.WriteLine(
                $"[segmentation] Model loaded: {modelPath}"
            );
        }

        public SegmentationResult? Segment(Stream image)
        {
            using var source = new Bitmap(image);
            using var original = new Bitmap(source);

            int originalWidth = original.Width;
            int originalHeight = original.Height;

            float scale = Math.Min(
                (float)InputSize / originalWidth,
                (float)InputSize / originalHeight
            );

            int resizedWidth = (int)Math.Round(originalWidth * scale);
            int resizedHeight = (int)Math.Round(originalHeight * scale);

            int padX = (InputSize - resizedWidth) / 2;
            int padY = (InputSize - resizedHeight) / 2;

            using var letterbox = new Bitmap(
                InputSize,
                InputSize,
                PixelFormat.Format24bppRgb
            );

            using (var graphics = Graphics.FromImage(letterbox))
            {
                graphics.Clear(Color.FromArgb(114, 114, 114));

                graphics.InterpolationMode =
                    InterpolationMode.HighQualityBilinear;

                graphics.DrawImage(
                    original,
                    new Rectangle(
                        padX,
                        padY,
                        resizedWidth,
                        resizedHeight
                    )
                );
            }

            var tensor = new DenseTensor<float>(
                new[] { 1, 3, InputSize, InputSize }
            );

            for (int y = 0; y < InputSize; y++)
            {
                for (int x = 0; x < InputSize; x++)
                {
                    Color pixel = letterbox.GetPixel(x, y);

                    tensor[0, 0, y, x] = pixel.R / 255f;
                    tensor[0, 1, y, x] = pixel.G / 255f;
                    tensor[0, 2, y, x] = pixel.B / 255f;
                }
            }

            string inputName = _session.InputMetadata.Keys.First();

            var inputs = new List<NamedOnnxValue>
            {
                NamedOnnxValue.CreateFromTensor(inputName, tensor)
            };

            using var results = _session.Run(inputs);

            var output0 = results
                .First(r => r.Name == "output0")
                .AsTensor<float>()
                .ToArray();

            var output1 = results
                .First(r => r.Name == "output1")
                .AsTensor<float>()
                .ToArray();

            var detections = DecodeDetections(output0);

            detections = ApplyNms(detections);

            if (detections.Count == 0)
                return null;

            foreach (var detection in detections)
            {
                detection.X1 = Clamp(
                    (detection.X1 - padX) / scale,
                    0, originalWidth
                );

                detection.Y1 = Clamp(
                    (detection.Y1 - padY) / scale,
                    0, originalHeight
                );

                detection.X2 = Clamp(
                    (detection.X2 - padX) / scale,
                    0, originalWidth
                );

                detection.Y2 = Clamp(
                    (detection.Y2 - padY) / scale,
                    0, originalHeight
                );
            }

            int x1 = Math.Max(
                0, (int)Math.Floor(detections.Min(d => d.X1))
            );

            int y1 = Math.Max(
                0, (int)Math.Floor(detections.Min(d => d.Y1))
            );

            int x2 = Math.Min(
                originalWidth,
                (int)Math.Ceiling(detections.Max(d => d.X2))
            );

            int y2 = Math.Min(
                originalHeight,
                (int)Math.Ceiling(detections.Max(d => d.Y2))
            );

            int cropWidth = x2 - x1;
            int cropHeight = y2 - y1;

            if (cropWidth <= 0 || cropHeight <= 0)
                return null;

            var mask = new bool[originalWidth, originalHeight];

            foreach (var detection in detections)
            {
                int left = Math.Max(0, (int)Math.Floor(detection.X1));
                int top = Math.Max(0, (int)Math.Floor(detection.Y1));
                int right = Math.Min(originalWidth, (int)Math.Ceiling(detection.X2));
                int bottom = Math.Min(originalHeight, (int)Math.Ceiling(detection.Y2));

                for (int y = top; y < bottom; y++)
                {
                    for (int x = left; x < right; x++)
                    {

                        float modelX = x * scale + padX;
                        float modelY = y * scale + padY;

                        if (modelX < detection.ModelX1 ||
                            modelX >= detection.ModelX2 ||
                            modelY < detection.ModelY1 ||
                            modelY >= detection.ModelY2)
                            continue;

                        int protoX = Math.Clamp(
                            (int)(modelX / 4f), 0, MaskSize - 1
                        );

                        int protoY = Math.Clamp(
                            (int)(modelY / 4f), 0, MaskSize - 1
                        );

                        float maskValue = 0f;

                        for (int c = 0; c < MaskChannels; c++)
                        {
                            int index =
                                c * MaskSize * MaskSize +
                                protoY * MaskSize +
                                protoX;

                            maskValue +=
                                detection.MaskCoefficients[c] *
                                output1[index];
                        }

                        float probability = 1f / (1f + (float)Math.Exp(-maskValue));

                        if (probability > 0.5f)
                            mask[x, y] = true;
                    }
                }
            }

            using var overlay = new Bitmap(original);

            for (int y = 0; y < originalHeight; y++)
            {
                for (int x = 0; x < originalWidth; x++)
                {
                    if (!mask[x, y])
                        continue;

                    Color oldColor = overlay.GetPixel(x, y);

                    Color newColor = Color.FromArgb(
                        oldColor.A,
                        (oldColor.R + 255) / 2,
                        oldColor.G / 2,
                        oldColor.B / 2
                    );

                    overlay.SetPixel(x, y, newColor);
                }
            }

            using var crop = original.Clone(
                new Rectangle(x1, y1, cropWidth, cropHeight),
                PixelFormat.Format24bppRgb
            );

            return new SegmentationResult(
                BitmapToBytes(overlay),
                BitmapToBytes(crop),
                detections.Max(d => d.Confidence),
                x1,
                y1,
                cropWidth,
                cropHeight
            );
        }

        private List<Detection> DecodeDetections(float[] output)
        {
            const int candidates = 8400;
            const int valuesPerCandidate = 37;

            var detections = new List<Detection>();

            for (int i = 0; i < candidates; i++)
            {
                // Формат output0: [1, 37, 8400]
                float confidence = output[4 * candidates + i];

                if (confidence < _confidenceThreshold)
                    continue;

                float centerX = output[0 * candidates + i];
                float centerY = output[1 * candidates + i];
                float width = output[2 * candidates + i];
                float height = output[3 * candidates + i];

                var coefficients = new float[MaskChannels];

                for (int c = 0; c < MaskChannels; c++)
                {
                    coefficients[c] =
                        output[(5 + c) * candidates + i];
                }

                detections.Add(new Detection
                {
                    X1 = centerX - width / 2f,
                    Y1 = centerY - height / 2f,
                    X2 = centerX + width / 2f,
                    Y2 = centerY + height / 2f,

                    ModelX1 = centerX - width / 2f,
                    ModelY1 = centerY - height / 2f,
                    ModelX2 = centerX + width / 2f,
                    ModelY2 = centerY + height / 2f,

                    Confidence = confidence,
                    MaskCoefficients = coefficients
                });
            }

            return detections;
        }

        private List<Detection> ApplyNms(List<Detection> detections)
        {
            var sorted = detections
                .OrderByDescending(d => d.Confidence)
                .ToList();

            var selected = new List<Detection>();

            while (sorted.Count > 0)
            {
                var best = sorted[0];
                selected.Add(best);
                sorted.RemoveAt(0);

                sorted = sorted
                    .Where(d => CalculateIoU(best, d) < _iouThreshold)
                    .ToList();
            }

            return selected;
        }

        private static float CalculateIoU(Detection a, Detection b)
        {
            float x1 = Math.Max(a.X1, b.X1);
            float y1 = Math.Max(a.Y1, b.Y1);
            float x2 = Math.Min(a.X2, b.X2);
            float y2 = Math.Min(a.Y2, b.Y2);

            float intersection = Math.Max(0, x2 - x1) *
                                 Math.Max(0, y2 - y1);

            float areaA = (a.X2 - a.X1) * (a.Y2 - a.Y1);
            float areaB = (b.X2 - b.X1) * (b.Y2 - b.Y1);

            float union = areaA + areaB - intersection;

            return union <= 0 ? 0 : intersection / union;
        }

        private static float Clamp(float value, float min, float max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        private static byte[] BitmapToBytes(Bitmap bitmap)
        {
            using var stream = new MemoryStream();
            bitmap.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }

        private sealed class Detection
        {
            public float X1, Y1, X2, Y2;
            public float ModelX1, ModelY1, ModelX2, ModelY2;
            public float Confidence;
            public float[] MaskCoefficients = Array.Empty<float>();
        }

        public void Dispose()
        {
            _session.Dispose();
        }
    }
}