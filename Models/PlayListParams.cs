namespace Walkabout.Models
{
    public record PlayListParams
    {
        public List<string> IdsToPlay { get; set; } = new List<string>();

        public int? MinutesToFinish { get; set; } = 48;
        public string? Url {  get; set; }
        public int PlaylistDurationMinutes { get; set; } = 0;
        public int CurrentIndex { get; set; } = 0;
        public int DowloadProgress { get; set; } = 0;
        public double PlaybackRate { get { return (double)PlaylistDurationMinutes / (MinutesToFinish ?? PlaylistDurationMinutes); } }
        public bool Valid { get { return DowloadProgress > 0; } }
        public bool ReadyToPlay { get { return IdsToPlay.Count > 0 && DowloadProgress == 100; } }


    }
}