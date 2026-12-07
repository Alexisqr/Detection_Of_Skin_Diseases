namespace WebApplication1.Services
{
    public record SkinPrediction(string Label, float Probability);

    public interface ISkinDiseaseService
    {
        Task<List<SkinPrediction>> ClassifyAsync(Stream image, string? animalType);
    }

    // Класифікація шкірних захворювань: окрема модель для собак (SkinDog) і котів (SkinCat),
    // налаштовуються в appsettings.json, секція "BreedModels"
    public class SkinDiseaseService : ISkinDiseaseService
    {
        private readonly BreedPredictionService _models;

        public SkinDiseaseService(BreedPredictionService models)
        {
            _models = models;
        }

        public static string KeyFor(string? animalType) =>
            string.Equals(animalType, "Cat", StringComparison.OrdinalIgnoreCase) ? "SkinCat" : "SkinDog";

        public async Task<List<SkinPrediction>> ClassifyAsync(Stream image, string? animalType)
        {
            using var ms = new MemoryStream();
            await image.CopyToAsync(ms);
            ms.Position = 0;

            return _models.Predict(KeyFor(animalType), ms, top: int.MaxValue)
    .Select(p => new SkinPrediction(p.PredictedBreed, p.Probability))
    .ToList();
        }
    }
}