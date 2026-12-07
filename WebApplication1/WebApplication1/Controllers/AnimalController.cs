using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using WebApplication1.Data;
using WebApplication1.Services;

namespace WebApplication1.Controllers
{
    public class CreateAnimalRequest
    {
        public string Name { get; set; } = "";
        public string? Description { get; set; }
        public bool IsAvailableForAdoption { get; set; }
        public string TypeAnimal { get; set; } = "";
        public string Sex { get; set; } = "";
        public string? Age { get; set; }
        public bool Sterilization { get; set; }
        public string Breed { get; set; } = "";
        public bool SkinDiseases { get; set; }
        public string? ShelterID { get; set; }
        public IFormFile? Photo { get; set; }
        public IFormFile? SkinDiseasesPhoto { get; set; }
        public List<string>? SkinDiseasesPrediction { get; set; }
    }

    [ApiController]
    [Route("api/v1/[controller]")]
    public class AnimalController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IWebHostEnvironment _env;
        private readonly ISkinDiseaseService _skin;
        private readonly BreedPredictionService _breeds;

        public AnimalController(AppDbContext db, IWebHostEnvironment env,
            ISkinDiseaseService skin, BreedPredictionService breeds)
        {
            _db = db;
            _env = env;
            _skin = skin;
            _breeds = breeds;
        }

        [HttpGet("GetFilters")]
        public IActionResult GetFilters() => Ok(new
        {
            Locations = new[] { "Chernivtsi" },
            TypeAnimal = new[] { "Dog", "Cat" },
            Sex = new[] { "M", "F" },
            Shelter = new[] { "Shelter 1" }
        });

        [HttpGet("GetBreeds")]
        public IActionResult GetBreeds(string typeAnimal) => Ok(_breeds.GetBreeds(typeAnimal));

        [HttpPost]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> Create([FromForm] CreateAnimalRequest request)
        {
            double.TryParse(request.Age?.Replace(',', '.'), NumberStyles.Any,
                CultureInfo.InvariantCulture, out var age);

            var animal = new Animal
            {
                Name = request.Name,
                Description = request.Description,
                IsAvailableForAdoption = request.IsAvailableForAdoption,
                TypeAnimal = request.TypeAnimal,
                Sex = request.Sex,
                Age = age,
                Sterilization = request.Sterilization,
                Breed = request.Breed,
                SkinDiseases = request.SkinDiseases,
                ShelterID = request.ShelterID,
                PhotoFile = await SaveFileAsync(request.Photo),
                SkinPhotoFile = await SaveFileAsync(request.SkinDiseasesPhoto)
            };

            var skinResults = new List<SkinPrediction>();
            string? skinError = null;
            if (request.SkinDiseasesPhoto is { Length: > 0 })
            {
                skinError = _breeds.GetUnavailableReason(SkinDiseaseService.KeyFor(request.TypeAnimal));
                if (skinError == null)
                {
                    try
                    {
                        await using var stream = request.SkinDiseasesPhoto.OpenReadStream();
                        skinResults = await _skin.ClassifyAsync(stream, request.TypeAnimal);
                        animal.SkinPredictionJson = JsonSerializer.Serialize(skinResults);
                    }
                    catch (Exception ex)
                    {
                        skinError = "Помилка класифікації: " + ex.Message;
                    }
                }
            }

            _db.Animals.Add(animal);
            await _db.SaveChangesAsync();

            return Ok(new
            {
                ID = animal.Id,
                SkinDiseasesPrediction = skinResults,
                SkinDiseasesError = skinError
            });
        }

        private async Task<string?> SaveFileAsync(IFormFile? file)
        {
            if (file == null || file.Length == 0) return null;

            // Поза wwwroot, щоб npm run build не видаляв фото
            var dir = Path.Combine(_env.ContentRootPath, "uploads");
            Directory.CreateDirectory(dir);

            var fileName = $"{Guid.NewGuid()}{Path.GetExtension(file.FileName)}";
            await using var fs = System.IO.File.Create(Path.Combine(dir, fileName));
            await file.CopyToAsync(fs);
            return fileName;
        }
    }
}