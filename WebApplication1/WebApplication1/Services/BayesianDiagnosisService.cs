using WebApplication1.Models;

namespace WebApplication1.Services
{
    public class BayesianDiagnosisService
    {
        private readonly BreedPredispositionService _predispositionService;

        public BayesianDiagnosisService(
            BreedPredispositionService predispositionService)
        {
            _predispositionService = predispositionService;
        }

        public List<BayesianDiagnosisResult> Analyze(
            List<SkinPrediction> skinPredictions,
            string animalType,
            string breed,
            double? ageYears)
        {
            var breedRecords = _predispositionService.GetByBreed(
                animalType,
                breed
            );

            var results = new List<BayesianDiagnosisResult>();

            foreach (var prediction in skinPredictions)
            {

                var matchingRecords = breedRecords
                    .Where(r => string.Equals(
                        r.Disease,
                        prediction.Label,
                        StringComparison.OrdinalIgnoreCase
                    ))
                    .ToList();

                var result = new BayesianDiagnosisResult
                {
                    Disease = prediction.Label,
                    OriginalProbability = prediction.Probability,
                    HasBreedPredisposition = false,
                    UpdatedProbability = null
                };
                if (matchingRecords.Count == 0)
                {
                    result.Explanation =
                        "Для цієї породи немає відповідних статистичних даних.";

                    results.Add(result);
                    continue;
                }

                if (string.Equals(
                    animalType,
                    "Cat",
                    StringComparison.OrdinalIgnoreCase))
                {
                    var catRecord = matchingRecords.First();

                    result.HasBreedPredisposition = true;

                    result.Explanation =
                        $"У дослідженні зафіксовано {catRecord.SampleCases} " +
                        $"випадків із {catRecord.SampleTotal} тварин цієї породи. " +
                        "Ці дані мають описовий характер і не використовуються " +
                        "для числової корекції прогнозу.";

                    results.Add(result);
                    continue;
                }

                string? ageGroup = null;

                if (ageYears.HasValue)
                {
                    if (ageYears.Value < 2)
                        ageGroup = "under2";
                    else if (ageYears.Value > 4)
                        ageGroup = "over4";
                }

                if (ageGroup == null)
                {
                    result.Explanation =
                        "Для цієї породи є статистичні дані, але вік " +
                        "не належить до досліджених вікових груп.";

                    results.Add(result);
                    continue;
                }

                var ageRecord = matchingRecords.FirstOrDefault(
     r => string.Equals(
         r.AgeGroup,
         ageGroup,
         StringComparison.OrdinalIgnoreCase
     )
     && r.UsableForBayesian
     && r.OddsRatio.HasValue
     && r.OddsRatio.Value > 0
 );

                if (ageRecord == null)
                {
                    result.Explanation =
                        "Для цієї породи та вікової групи немає " +
                        "статистичних даних, придатних для числового оновлення.";

                    results.Add(result);
                    continue;
                }

                
                double oddsRatio = ageRecord.OddsRatio!.Value;

                double originalProbability = prediction.Probability;


                originalProbability = Math.Clamp(
                    originalProbability, 0.000001, 0.999999
                );

                double updatedProbability =
                    (originalProbability * oddsRatio) /
                    (1 - originalProbability + originalProbability * oddsRatio);


                result.HasBreedPredisposition = true;
                result.BreedOddsRatio = oddsRatio;
                result.UpdatedProbability = updatedProbability;

                result.Explanation =
                    $"Початкова ймовірність: {originalProbability:P2}. " +
                    $"OR = {oddsRatio}. " +
                    $"Оновлена оцінка: {updatedProbability:P2}. " +
                    $"Джерело: {ageRecord.Source}. " +
                    "Результат є експериментальним і потребує подальшої валідації.";

                results.Add(result);

            
            }

            return results;
        }
    }
}
