namespace FluentMath.Models.Converters
{
    // one unit a converter offers:
    // - Id: what the math runs on and what is saved
    // - Symbol: what the rate line and the unit list show
    // - DisplayName: what the unit picker shows
    public class UnitInfo
    {
        public string Id { get; set; } = "";
        public string Symbol { get; set; } = "";
        public string DisplayName { get; set; } = "";
    }
}
