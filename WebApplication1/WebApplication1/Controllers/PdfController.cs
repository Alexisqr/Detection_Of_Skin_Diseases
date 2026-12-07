using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using WebApplication1.Data;
using WebApplication1.Services;

namespace WebApplication1.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class PdfController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IWebHostEnvironment _env;

        public PdfController(AppDbContext db, IWebHostEnvironment env)
        {
            _db = db;
            _env = env;
        }

        [HttpGet("GenerateAnimalPdf/{id:int}")]
        public async Task<IActionResult> GenerateAnimalPdf(int id)
        {
            var animal = await _db.Animals.FindAsync(id);
            if (animal == null) return NotFound();

            var photo = ReadUpload(animal.PhotoFile);
            var skinPhoto = ReadUpload(animal.SkinPhotoFile);
            var predictions = string.IsNullOrEmpty(animal.SkinPredictionJson)
                ? new List<SkinPrediction>()
                : JsonSerializer.Deserialize<List<SkinPrediction>>(animal.SkinPredictionJson)
                  ?? new List<SkinPrediction>();

            var pdf = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(30);
                    page.DefaultTextStyle(x => x.FontFamily("Arial").FontSize(12));

                    page.Header().Text($"Animal: {animal.Name}").FontSize(22).Bold();

                    page.Content().PaddingVertical(10).Column(col =>
                    {
                        col.Spacing(6);

                        col.Item().Text($"Type: {animal.TypeAnimal}");
                        col.Item().Text($"Breed: {animal.Breed}");
                        col.Item().Text($"Sex: {animal.Sex}");
                        col.Item().Text($"Age: {animal.Age}");
                        col.Item().Text($"Sterilization: {(animal.Sterilization ? "Yes" : "No")}");
                        col.Item().Text($"Available for adoption: {(animal.IsAvailableForAdoption ? "Yes" : "No")}");

                        if (!string.IsNullOrWhiteSpace(animal.Description))
                            col.Item().Text($"Description: {animal.Description}");

                        if (photo != null)
                            col.Item().PaddingTop(10).Height(220).Image(photo).FitArea();

                        if (animal.SkinDiseases)
                        {
                            col.Item().PaddingTop(10).Text("Skin disease classification").FontSize(16).Bold();

                            if (skinPhoto != null)
                                col.Item().Height(220).Image(skinPhoto).FitArea();

                            if (predictions.Count == 0)
                                col.Item().Text("No classification available.");
                            else
                                foreach (var p in predictions.OrderByDescending(x => x.Probability))
                                    col.Item().Text($"{p.Label}: {p.Probability:P1}");
                        }
                    });
                });
            }).GeneratePdf();

            return File(pdf, "application/pdf", $"animal-{animal.Id}.pdf");
        }

        private byte[]? ReadUpload(string? fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            var path = Path.Combine(_env.ContentRootPath, "uploads", fileName);
            return System.IO.File.Exists(path) ? System.IO.File.ReadAllBytes(path) : null;
        }
    }
}