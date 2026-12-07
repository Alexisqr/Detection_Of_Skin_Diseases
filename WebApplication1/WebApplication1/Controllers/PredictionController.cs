using Microsoft.AspNetCore.Mvc;
using WebApplication1.Services;

namespace WebApplication1.Controllers
{
    [Route("api/v1/[controller]")]
    [ApiController]
    public class PredictionController : ControllerBase
    {
        private readonly BreedPredictionService _models;
        private readonly ISkinDiseaseService _skinDiseaseService;
        private readonly BayesianDiagnosisService _bayesianService;
        private readonly SegmentationService _segmentationService;
        private readonly IWebHostEnvironment _env;
        public PredictionController(
    BreedPredictionService models,
    ISkinDiseaseService skinDiseaseService,
    BayesianDiagnosisService bayesianService,
     IWebHostEnvironment env,
        SegmentationService segmentationService)
        {
            _models = models;
            _skinDiseaseService = skinDiseaseService;
            _bayesianService = bayesianService;
            _segmentationService = segmentationService;
            _env = env;
        }

        // Порода: фото (image) + тип тварини (animalType: Dog / Cat)
        // Повертає топ-3: [{ PredictedBreed, Probability }]
        [HttpPost("predict")]
        [Consumes("multipart/form-data")]
        public Task<IActionResult> Predict(IFormFile image, [FromForm] string animalType)
            => RunAsync(image, animalType);

        // Шкірні захворювання: фото (image) + тип тварини (animalType: Dog / Cat, за замовчуванням Dog)
        // Повертає топ-3: [{ PredictedBreed, Probability }], де PredictedBreed — назва діагнозу
        [HttpPost("predictSD")]
        [Consumes("multipart/form-data")]
        public Task<IActionResult> PredictSD(IFormFile image, [FromForm] string? animalType)
            => RunAsync(image, SkinDiseaseService.KeyFor(animalType));

        private async Task<IActionResult> RunAsync(IFormFile image, string modelKey)
        {
            if (image == null || image.Length == 0)
                return BadRequest("Завантажте зображення.");

            var reason = _models.GetUnavailableReason(modelKey);
            if (reason != null)
                return BadRequest(reason);

            using var stream = new MemoryStream();
            await image.CopyToAsync(stream);
            stream.Position = 0;

            return Ok(_models.Predict(modelKey, stream));

        }

        [HttpGet("segment/{id:guid}/{imageType}")]
        public IActionResult GetSegmentImage(Guid id, string imageType)
        {
            string fileName = imageType.ToLowerInvariant() switch
            {
                "overlay" => "overlay.png",
                "crop" => "crop.png",
                _ => ""
            };

            if (string.IsNullOrEmpty(fileName))
                return BadRequest("Невідомий тип зображення.");

            var filePath = Path.Combine(
                _env.ContentRootPath,
                "App_Data",
                "Segmentation",
                id.ToString(),
                fileName
            );

            if (!System.IO.File.Exists(filePath))
                return NotFound("Зображення не знайдено.");

            var bytes = System.IO.File.ReadAllBytes(filePath);

            return File(bytes, "image/png");
        }

        // Сегментація шкірного ураження на фото собаки
        [HttpPost("segment")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> Segment(
       IFormFile image,
       [FromForm] string animalType)
        {
            if (image == null || image.Length == 0)
                return BadRequest("Завантажте зображення.");

            if (!string.Equals(animalType, "Dog", StringComparison.OrdinalIgnoreCase))
                return BadRequest("Сегментація доступна лише для собак.");

            using var stream = new MemoryStream();
            await image.CopyToAsync(stream);
            stream.Position = 0;

            var result = _segmentationService.Segment(stream);

            if (result == null)
                return NotFound("Не вдалося виявити шкірне ураження.");

            // Створюємо унікальну папку для результату сегментації
            var id = Guid.NewGuid();

            var folder = Path.Combine(
                _env.ContentRootPath,
                "App_Data",
                "Segmentation",
                id.ToString()
            );

            Directory.CreateDirectory(folder);

            // Зберігаємо зображення у форматі PNG
            await System.IO.File.WriteAllBytesAsync(
                Path.Combine(folder, "overlay.png"),
                result.OverlayImage
            );

            await System.IO.File.WriteAllBytesAsync(
                Path.Combine(folder, "crop.png"),
                result.CropImage
            );

            return Ok(new
            {
                Id = id,
                OverlayUrl = Url.Action(
                    nameof(GetSegmentImage),
                    new { id, imageType = "overlay" }
                ),
                CropUrl = Url.Action(
                    nameof(GetSegmentImage),
                    new { id, imageType = "crop" }
                ),
                Confidence = result.Confidence,
                X = result.X,
                Y = result.Y,
                Width = result.Width,
                Height = result.Height
            });
        }

        [HttpPost("analyzeSegmented/{id:guid}")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> AnalyzeSegmented(
            Guid id,
            IFormFile animalImage,
            [FromForm] double? ageYears)
        {
            if (animalImage == null || animalImage.Length == 0)
                return BadRequest("Завантажте фото тварини.");

            if (ageYears.HasValue && ageYears.Value < 0)
                return BadRequest("Вік не може бути від'ємним.");

            // Перевіряємо наявність результату сегментації
            var cropPath = Path.Combine(
                _env.ContentRootPath,
                "App_Data",
                "Segmentation",
                id.ToString(),
                "crop.png"
            );

            if (!System.IO.File.Exists(cropPath))
                return NotFound("Результат сегментації не знайдено.");

            // 1. Визначення породи за повним фото тварини
            using var animalStream = new MemoryStream();
            await animalImage.CopyToAsync(animalStream);
            animalStream.Position = 0;

            var breedPredictions = _models.Predict("Dog", animalStream);

            if (breedPredictions.Count == 0)
                return BadRequest("Не вдалося визначити породу.");

            var predictedBreed = breedPredictions.First();

            // 2. Класифікація сегментованого зображення
            var cropBytes = await System.IO.File.ReadAllBytesAsync(cropPath);

            await using var skinStream = new MemoryStream(cropBytes);

            var skinPredictions = await _skinDiseaseService.ClassifyAsync(
                skinStream,
                "Dog"
            );

            // 3. Байєсівський аналіз
            var diagnosisResults = _bayesianService.Analyze(
                skinPredictions,
                "Dog",
                predictedBreed.PredictedBreed,
                ageYears
            );

            return Ok(new
            {
                SegmentationId = id,
                AnimalType = "Dog",

                PredictedBreed = predictedBreed.PredictedBreed,
                BreedProbability = predictedBreed.Probability,

                AgeYears = ageYears,

                SkinPredictions = skinPredictions,
                BayesianDiagnosis = diagnosisResults
            });
        }

        // Комплексний аналіз тварини: порода + шкірні захворювання + породні схильності
        [HttpPost("analyze")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> Analyze(
            IFormFile animalImage,
            IFormFile skinImage,
            [FromForm] string animalType,
            [FromForm] double? ageYears)
        {

            if (animalImage == null || animalImage.Length == 0)
                return BadRequest("Завантажте фото тварини.");

            if (skinImage == null || skinImage.Length == 0)
                return BadRequest("Завантажте фото шкіри.");

            if (!string.Equals(animalType, "Dog", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(animalType, "Cat", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("Тип тварини має бути Dog або Cat.");
            }

            if (ageYears.HasValue && ageYears.Value < 0)
                return BadRequest("Вік не може бути від'ємним.");


            using var animalStream = new MemoryStream();
            await animalImage.CopyToAsync(animalStream);
            animalStream.Position = 0;

            var breedPredictions = _models.Predict(animalType, animalStream);

            if (breedPredictions.Count == 0)
                return BadRequest("Не вдалося визначити породу.");

            var predictedBreed = breedPredictions.First();

            using var skinStream = new MemoryStream();
            await skinImage.CopyToAsync(skinStream);
            skinStream.Position = 0;

            var skinPredictions = await _skinDiseaseService.ClassifyAsync(
                skinStream,
                animalType
            );

            var diagnosisResults = _bayesianService.Analyze(
                skinPredictions,
                animalType,
                predictedBreed.PredictedBreed,
                ageYears
            );

            return Ok(new
            {
                AnimalType = animalType,
                PredictedBreed = predictedBreed.PredictedBreed,
                BreedProbability = predictedBreed.Probability,
                AgeYears = ageYears,
                SkinPredictions = skinPredictions,
                BayesianDiagnosis = diagnosisResults
            });
        }
    }
}