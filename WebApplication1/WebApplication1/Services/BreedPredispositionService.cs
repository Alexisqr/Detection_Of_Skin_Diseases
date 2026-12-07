using System.Text.Json;
using WebApplication1.Models;

namespace WebApplication1.Services
{
    public class BreedPredispositionService
    {
        private readonly List<BreedPredisposition> _dogPredispositions;
        private readonly List<BreedPredisposition> _catPredispositions;

        public BreedPredispositionService(IWebHostEnvironment environment)
        {
            string filePath = Path.Combine(
                environment.ContentRootPath,
                "Model",
                "breed_predispositions.json"
            );

            string json = File.ReadAllText(filePath);

            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;

            _dogPredispositions = JsonSerializer.Deserialize<List<BreedPredisposition>>(
                root.GetProperty("dogs").GetRawText(), options
            ) ?? new List<BreedPredisposition>();

            _catPredispositions = JsonSerializer.Deserialize<List<BreedPredisposition>>(
                root.GetProperty("cats").GetRawText(), options
            ) ?? new List<BreedPredisposition>();
        }

        public List<BreedPredisposition> GetByBreed(
            string? animalType,
            string breed)
        {
            var predispositions = string.Equals(
                animalType, "Cat", StringComparison.OrdinalIgnoreCase)
                ? _catPredispositions
                : _dogPredispositions;

            return predispositions
                .Where(p => string.Equals(
                    p.Breed, breed, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
    }
}