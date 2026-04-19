using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using StarFederation.Datastar.DependencyInjection;
using System.Diagnostics;
using Walkabout.Models;
using YoutubeDLSharp;
using YoutubeDLSharp.Options;

namespace Walkabout.Controllers
{
    public partial class HomeController : Controller
    {
        public required IDatastarService _datastarService;
        private IBackgroundTaskQueue _queue;
        public required ISseChannel _chan;
        private static readonly string AUDIO_DIR = Path.Combine(Environment.GetEnvironmentVariable("UPLOAD_ROOT") ?? "", "uploads");



        private readonly IViewRenderService _viewRenderService;


        [HttpGet("/audio/{fileName}")]
        public IActionResult GetAudio(string fileName)
        {

            foreach (var entry in Directory.GetFileSystemEntries(AUDIO_DIR))
            {
                Console.WriteLine(entry);
            }
            if (string.IsNullOrWhiteSpace(fileName))
                return BadRequest();

            // Prevent directory traversal attacks
            fileName = Path.GetFileName(fileName);

            var audioPath = Path.GetFullPath(Path.Combine(AUDIO_DIR, fileName));

            if (!System.IO.File.Exists(audioPath))
                return NotFound();
            // 1. Initialize the provider
            var provider = new FileExtensionContentTypeProvider();

            // 2. Try to get the correct MIME type based on the extension
            if (!provider.TryGetContentType(audioPath, out string contentType))
            {
                // Fallback if the extension is unknown
                contentType = "application/octet-stream";
            }
            return PhysicalFile(audioPath, contentType, enableRangeProcessing: true);
        }

        public HomeController(IDatastarService datastarService, ISseChannel chan, IBackgroundTaskQueue queue, IViewRenderService renderService)
        {
            _datastarService = datastarService;
            _queue = queue;
            _chan = chan;
            _viewRenderService = renderService;
        }
        public IActionResult Index(PlayListParams playListParams)
        {
            return View(playListParams);
        }
        [HttpPost("/submit")]
        public async Task<IActionResult> Submit(CancellationToken tok)
        {
            var playlistParams = await _datastarService.ReadSignalsAsync<PlayListParams>();

            await _queue.QueueAsync(async ct =>
            {
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(tok, ct);
                await ProcessPlaylist(linkedCts.Token, playlistParams);
            });

            return Accepted();
        }

        [HttpPost("/playListItemFinish")]
        public async Task<IActionResult> PlayListItemFinish(CancellationToken tok)
        {
            var playlistParams = await _datastarService.ReadSignalsAsync<PlayListParams>();
            if (playlistParams?.CurrentIndex < playlistParams?.IdsToPlay.Count - 1)
            {
                playlistParams.CurrentIndex++;
                await UpdateUiAsync(playlistParams);
                await Task.Delay(1000);


                await SetPlaybackRate(playlistParams);
                await _chan.Chan.Writer.WriteAsync(new JSFragment { S = "document.getElementById('player').play()" });

            }
            return Accepted();
        }
        private bool IsFileLocked(string filePath)
        {
            try
            {
                using var stream = System.IO.File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.None);
                // If we can open it exclusively, it's NOT locked.
                return false;
            }
            catch (IOException)
            {
                // The file is currently being written to or processed.
                return true;
            }
        }
        private async Task SetPlaybackRate(PlayListParams playlistParams)
        {

            await _chan.Chan.Writer.WriteAsync(new JSFragment { S = $"document.getElementById('player').playbackRate={playlistParams.PlaybackRate}" });
            await UpdateUiAsync(playlistParams);
        }
        private async Task ProcessPlaylist(CancellationToken tok, PlayListParams? playlistParams) 
        {
            Console.WriteLine($"received {playlistParams}");

            playlistParams.PlaylistDurationMinutes = 0;
            playlistParams.CurrentIndex = 0;
            playlistParams.IdsToPlay.Clear();

            Directory.CreateDirectory(AUDIO_DIR);

            var di = new DirectoryInfo(AUDIO_DIR);
            foreach (var file in di.GetFiles()) file.Delete();
            foreach (var dir in di.GetDirectories()) dir.Delete(true);

            var ytdl = new YoutubeDL
            {
                OutputFolder = AUDIO_DIR,
                // Match the conversion format to avoid "extensionless" files
                OutputFileTemplate = "%(id)s.%(ext)s"


            };

            var result = await ytdl.RunVideoDataFetch(playlistParams.Url);
            var playlistData = result.Data.Entries;
            int count = playlistData.Length;

            playlistParams.IdsToPlay = [.. playlistData.Select(d => $"{d.ID}.opus")];
            playlistParams.PlaylistDurationMinutes = (int)playlistData.Sum(d => (d?.Duration ?? 0) / 60);
            await SetPlaybackRate(playlistParams);
            // --- Integer-based Progress Tracking ---
            // We treat 10,000 units as 100% per file. 
            // Total units for the whole playlist = count * 10,000.
            int[] progresses = new int[count];
            long totalUnitsProgress = 0;
            int lastPercent = 0;

            var tasks = playlistData
                .Select((item, index) =>
                {
                    var progress = new Progress<DownloadProgress>(p =>
                    {
                        // Convert 0.0-1.0 to 0-10,000
                        int currentFileUnits = (int)(p.Progress * 10000);
                        int prev = progresses[index];
                        int delta = currentFileUnits - prev;

                        if (delta <= 0) return;

                        progresses[index] = currentFileUnits;

                        // Native Interlocked.Add on long (no custom wrapper needed)
                        long newTotalUnits = Interlocked.Add(ref totalUnitsProgress, delta);

                        // Calculate percentage based on total possible units
                        int percent = (int)(newTotalUnits / (count * 100));
                        if (percent <= lastPercent) return;
                        percent = Math.Min(percent, 100);
                        lastPercent = percent;
                        playlistParams.DowloadProgress = percent;
                        _ = UpdateUiAsync(playlistParams);
                    });

                    return Task.Run(async () =>
                    {
                        await ytdl.RunAudioDownload(
                            item.Url,
                            overrideOptions: new OptionSet() { Print = new[] { "after_move:filepath" } },
                            format: YoutubeDLSharp.Options.AudioConversionFormat.Opus,
                            ct: tok,
                            progress: progress);

                    }, tok);
                })
                .ToArray();

            try
            {
                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException)
            {
                await UpdateUiAsync(playlistParams);
                return;
            }
            foreach (var id in playlistParams.IdsToPlay)
            {
                var path = Path.Combine(AUDIO_DIR, id);
                int maxRetries = 10;
                int delayMs = 500;

                // Loop while the file IS locked
                while (!System.IO.File.Exists(path)&&IsFileLocked(path) && maxRetries > 0)
                {
                    await Task.Delay(delayMs);
                    maxRetries--;
                }
            }

            playlistParams.DowloadProgress = 100;
            _ = UpdateUiAsync(playlistParams);

        }

        private void VideoDownloaded(object sender, FileSystemEventArgs e)
        {
            throw new NotImplementedException();
        }


        [HttpGet("/longstream")]
        public async Task LongStream()
        {

            //Response.Headers.Append("Content-Type", "text/event-stream");
            //Response.Headers.Append("Cache-Control", "no-cache");
            //Response.Headers.Append("Connection", "keep-alive");
            await foreach (var message in _chan.Chan.Reader.ReadAllAsync())
            {
                Console.WriteLine($"message: {message}");
                await (message switch
                {
                    PlayListParams p => _datastarService.PatchSignalsAsync<PlayListParams>(p),
                    HTMLFragment f => _datastarService.PatchElementsAsync(f.S),
                    JSFragment f => _datastarService.ExecuteScriptAsync(f.S),
                    _ => Task.CompletedTask
                });
            }
        }
        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
        async Task UpdateUiAsync(PlayListParams playlistParams)
        {
            string htmlString = await _viewRenderService
                .RenderToStringAsync(".\\Views\\Home\\Index.cshtml", playlistParams);

            await _chan.Chan.Writer
                .WriteAsync(new Models.HTMLFragment { S = htmlString });
        }
    }
}