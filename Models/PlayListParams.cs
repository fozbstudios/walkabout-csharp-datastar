namespace Walkabout.Models
{
    public record PlayListParams
    {
        public int? MinutesToFinish { get; set; } = 48;
        public string? Url {  get; set; }
        public bool Valid {  get; set; }=false;
        public bool ReadyToPlay {  get; set; }=false;
        public int PlaylistDurationMinutes { get; set; } = 0;
        public int CurrentIndex { get; set; } = 0;
        public int DowloadProgress { get; set; } = 0;
        public double PlaybackRate { get; set; } = 1.0;



       public List<string> IdsToPlay {  get; set; }=new List<string>();
    }
}