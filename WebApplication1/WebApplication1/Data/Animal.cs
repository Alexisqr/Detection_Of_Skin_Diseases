namespace WebApplication1.Data
{
    public class Animal
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string? Description { get; set; }
        public bool IsAvailableForAdoption { get; set; }
        public string TypeAnimal { get; set; } = "";
        public string Sex { get; set; } = "";
        public double Age { get; set; }
        public bool Sterilization { get; set; }
        public string Breed { get; set; } = "";
        public bool SkinDiseases { get; set; }
        public string? ShelterID { get; set; }

        public string? PhotoFile { get; set; }
        public string? SkinPhotoFile { get; set; }
        // JSON: список { Label, Probability }
        public string? SkinPredictionJson { get; set; }
    }
}
