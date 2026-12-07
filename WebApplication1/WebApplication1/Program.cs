using Microsoft.EntityFrameworkCore;
using WebApplication1.Data;
using WebApplication1.Services;

QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddControllers()
    // Залишає імена полів як у C# (TypeAnimal, ID ...), саме їх чекає фронтенд
    .AddJsonOptions(o => o.JsonSerializerOptions.PropertyNamingPolicy = null);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite("Data Source=animals.db"));

// Моделі порід (собаки/коти): Singleton, щоб не завантажувати ONNX на кожен запит
builder.Services.AddSingleton<BreedPredictionService>();
builder.Services.AddSingleton<BreedPredispositionService>();
builder.Services.AddScoped<ISkinDiseaseService, SkinDiseaseService>();
builder.Services.AddScoped<BayesianDiagnosisService>();
builder.Services.AddSingleton<SegmentationService>();

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var bayesianService =
        scope.ServiceProvider.GetRequiredService<BayesianDiagnosisService>();

    // Імітуємо результат моделі класифікації шкіри
    var skinPredictions = new List<SkinPrediction>
    {
        new SkinPrediction("demodicosis", 0.75f),
        new SkinPrediction("dermatitis", 0.15f),
        new SkinPrediction("healthy", 0.10f)
    };

    // Перевіряємо мопса віком 1 рік
    var results = bayesianService.Analyze(
        skinPredictions,
        "Dog",
        "pug",
        1
    );

    Console.WriteLine("SELFTEST: Bayesian analysis");

    foreach (var result in results)
    {
        Console.WriteLine(
            $"{result.Disease} | " +
            $"Probability={result.OriginalProbability} | " +
            $"OR={result.BreedOddsRatio} | " +
            $"Predisposition={result.HasBreedPredisposition}"
        );

        Console.WriteLine(result.Explanation);
    }
}



AppDomain.CurrentDomain.UnhandledException += (s, e) => Console.WriteLine("UNHANDLED: " + e.ExceptionObject);
AppDomain.CurrentDomain.ProcessExit += (s, e) => Console.WriteLine("PROCESS EXIT");

Console.WriteLine("SELFTEST: start");
try
{
    var modelPath = Path.Combine(app.Environment.ContentRootPath, "Model", "best_model_first.onnx");
    Console.WriteLine("SELFTEST: model exists = " + File.Exists(modelPath));

    using var session = new Microsoft.ML.OnnxRuntime.InferenceSession(modelPath);
    var inName = session.InputMetadata.Keys.First();
    Console.WriteLine("SELFTEST: session OK, input=" + inName
        + " dims=" + string.Join("x", session.InputMetadata[inName].Dimensions)
        + " output=" + string.Join(",", session.OutputMetadata.Keys));

    var tensor = new Microsoft.ML.OnnxRuntime.Tensors.DenseTensor<float>(new[] { 1, 224, 224, 3 });
    using var res = session.Run(new[] { Microsoft.ML.OnnxRuntime.NamedOnnxValue.CreateFromTensor(inName, tensor) });
    Console.WriteLine("SELFTEST: run OK");
}
catch (Exception ex) { Console.WriteLine("SELFTEST ERROR (onnx): " + ex); }

try
{
    using var bmp = new System.Drawing.Bitmap(10, 10);
    bmp.GetPixel(1, 1);
    Console.WriteLine("SELFTEST: GDI+ OK");
}
catch (Exception ex) { Console.WriteLine("SELFTEST ERROR (gdi): " + ex); }

using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreated();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthorization();

app.MapControllers();
app.MapFallbackToFile("index.html");

app.Run();