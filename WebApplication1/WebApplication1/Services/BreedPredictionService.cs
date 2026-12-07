using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.Drawing;
using System.Text.Json;


 
namespace WebApplication1.Services
{
    public record BreedPrediction(string PredictedBreed, float Probability);

    public class BreedPredictionService : IDisposable
    {
        private readonly Dictionary<string, Lazy<BreedModel>> _models =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _breedsPaths =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _modelPaths =
            new(StringComparer.OrdinalIgnoreCase);

        public BreedPredictionService(IWebHostEnvironment env, IConfiguration config)
        {
            foreach (var section in config.GetSection("BreedModels").GetChildren())
            {
                var modelPath = Path.Combine(env.ContentRootPath, "Model", section["Model"] ?? "");
                var breedsPath = Path.Combine(env.ContentRootPath, "Model", section["Breeds"] ?? "");

                _breedsPaths[section.Key] = breedsPath;
                _modelPaths[section.Key] = modelPath;
                var outputName = section["Output"]; 
                var preprocess = section["Preprocess"]; 
                _models[section.Key] = new Lazy<BreedModel>(() => new BreedModel(modelPath, breedsPath, outputName, preprocess));
            }
        }

      
        public string? GetUnavailableReason(string? animalType)
        {
            if (string.IsNullOrWhiteSpace(animalType) || !_models.ContainsKey(animalType))
                return $"Тип '{animalType}' відсутній у секції BreedModels в appsettings.json.";
            if (!File.Exists(_modelPaths[animalType]))
                return $"Файл моделі не знайдено: {_modelPaths[animalType]}";
            if (!File.Exists(_breedsPaths[animalType]))
                return $"Файл із класами не знайдено: {_breedsPaths[animalType]}";
            return null;
        }

        public bool Supports(string? animalType) => GetUnavailableReason(animalType) == null;

        public List<string> GetBreeds(string? animalType)
        {
            if (string.IsNullOrWhiteSpace(animalType)
                || !_breedsPaths.ContainsKey(animalType)
                || !File.Exists(_breedsPaths[animalType]))
                return new List<string>();

            return JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_breedsPaths[animalType!]))
                   ?? new List<string>();
        }

        public List<BreedPrediction> Predict(string animalType, Stream image, int top = 3)
        {
            var model = _models[animalType].Value;
            var scores = model.Run(image);
            var count = Math.Min(scores.Length, model.Breeds.Count);

            return Enumerable.Range(0, count)
                .Select(i => new BreedPrediction(model.Breeds[i], scores[i]))
                .OrderByDescending(p => p.Probability)
                .Take(top)
                .ToList();
        }

        public void Dispose()
        {
            foreach (var lazy in _models.Values)
                if (lazy.IsValueCreated) lazy.Value.Dispose();
        }

        private sealed class BreedModel : IDisposable
        {
            private readonly InferenceSession _session;
            private readonly string _inputName;
            private readonly string? _outputName;
            private readonly string _preprocess;
            private readonly int _height;
            private readonly int _width;

            public List<string> Breeds { get; }

            public BreedModel(string modelPath, string breedsPath, string? outputName, string? preprocess)
            {
                _preprocess = (preprocess ?? "rescale01").ToLowerInvariant();
                _session = new InferenceSession(modelPath);
                _outputName = outputName;

                _inputName = _session.InputMetadata.Keys.First();

                var dims = _session.InputMetadata[_inputName].Dimensions;
                _height = dims.Length == 4 && dims[1] > 0 ? dims[1] : 224;
                _width = dims.Length == 4 && dims[2] > 0 ? dims[2] : 224;

                Breeds = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(breedsPath))
                         ?? new List<string>();

                Console.WriteLine($"[model] {Path.GetFileName(modelPath)} | preprocess={_preprocess} | input={_inputName} {string.Join("x", dims)} | classes={Breeds.Count} | output={_outputName ?? string.Join(",", _session.OutputMetadata.Keys)}");
            }

            public float[] Run(Stream image)
            {
                var tensor = new DenseTensor<float>(new[] { 1, _height, _width, 3 });

                using (var bitmap = new Bitmap(image))
                using (var resized = new Bitmap(bitmap, new Size(_width, _height)))
                {
                    for (int y = 0; y < _height; y++)
                    {
                        for (int x = 0; x < _width; x++)
                        {
                            var c = resized.GetPixel(x, y);
                            float r, g, b;
                            switch (_preprocess)
                            {
                                case "raw255":     
                                    r = c.R; g = c.G; b = c.B;
                                    break;
                                case "minus1to1":  
                                    r = c.R / 127.5f - 1f; g = c.G / 127.5f - 1f; b = c.B / 127.5f - 1f;
                                    break;
                                case "caffe":       
                                    r = c.B - 103.939f; g = c.G - 116.779f; b = c.R - 123.68f;
                                    break;
                                default:           
                                    r = c.R / 255f; g = c.G / 255f; b = c.B / 255f;
                                    break;
                            }
                            tensor[0, y, x, 0] = r;
                            tensor[0, y, x, 1] = g;
                            tensor[0, y, x, 2] = b;
                        }
                    }
                }

                var inputs = new List<NamedOnnxValue>
                {
                    NamedOnnxValue.CreateFromTensor(_inputName, tensor)
                };

                Console.WriteLine($"[input] preprocess={_preprocess} first pixel (ch0,ch1,ch2) = {tensor[0, 0, 0, 0]:F3}, {tensor[0, 0, 0, 1]:F3}, {tensor[0, 0, 0, 2]:F3}; center = {tensor[0, _height / 2, _width / 2, 0]:F3}, {tensor[0, _height / 2, _width / 2, 1]:F3}, {tensor[0, _height / 2, _width / 2, 2]:F3}");

                using var results = _session.Run(inputs);
                var result = _outputName != null
                    ? results.FirstOrDefault(r => r.Name == _outputName)
                    : null;
                return (result ?? results.First()).AsEnumerable<float>().ToArray();
            }

            public void Dispose() => _session.Dispose();
        }
    }
}