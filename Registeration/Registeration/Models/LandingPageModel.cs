namespace Registration.Models
{
    public class ProgramModel
    {
        public string Icon        { get; set; } = "";
        public string Tag         { get; set; } = "";
        public string Name        { get; set; } = "";
        public string Description { get; set; } = "";
        public int    Years       { get; set; }
        public int    Units       { get; set; }
        public bool   IsFeatured  { get; set; }
    }

    public class FacultyModel
    {
        public string Avatar         { get; set; } = "";
        public string Name           { get; set; } = "";
        public string Role           { get; set; } = "";
        public string Specialization { get; set; } = "";
    }

    public class EventModel
    {
        public string Day         { get; set; } = "";
        public string Month       { get; set; } = "";
        public string Type        { get; set; } = "";
        public string Title       { get; set; } = "";
        public string Description { get; set; } = "";
        public string Icon        { get; set; } = "";
    }

    public class LandingPageModel
    {
        public string             EmploymentRate { get; set; } = "98%";
        public string             PartnerCount   { get; set; } = "42+";
        public int                StudentCount   { get; set; } = 2400;
        public List<ProgramModel> Programs       { get; set; } = new();
        public List<FacultyModel> Faculty        { get; set; } = new();
        public List<EventModel>   Events         { get; set; } = new();
    }
}
