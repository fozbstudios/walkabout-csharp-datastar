using AngleSharp.Dom;
using AspNetCoreGeneratedDocument;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Mvc;
using StarFederation.Datastar.DependencyInjection;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection.Metadata;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Walkabout.Models;
using YoutubeDLSharp;
using YoutubeExplode;
using YoutubeExplode.Exceptions;
using YoutubeExplode.Videos.Streams;
using YtdlpDotNet;

namespace Walkabout.Controllers
{
    public partial class HomeController : Controller
    {
        public required IDatastarService _datastarService;
        public required ISseChannel _chan;
        private static readonly string AUDIO_DIR=Path.Combine( Directory.GetCurrentDirectory(),"audio");
        private static readonly string USER_DIR = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        private static readonly string FFMPEG = Path.Combine(USER_DIR, @"scoop\shims\ffmpeg.exe");
        private static readonly string YTDLP = Path.Combine(USER_DIR, @"scoop\shims\yt-dlp.exe");



        private readonly IViewRenderService _viewRenderService;

        [GeneratedRegex(@"<script[^>]*>([\s\S]*?)<\/script>", RegexOptions.IgnoreCase, "en-US")]
        private static partial Regex ScriptTagRegex();

        public string ExtractScriptContent(string html)
        {
            var match = ScriptTagRegex().Match(html);
            if (!match.Success)
                return string.Empty;

            var g = match.Groups[1];

            ReadOnlySpan<char> jsSpan = html.AsSpan(g.Index, g.Length);

            jsSpan = jsSpan.Trim();

            return jsSpan.ToString();
        }

        [HttpGet("/audio/{fileName}")]
        public IActionResult GetAudio(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return BadRequest();

            // Prevent directory traversal attacks
            fileName = Path.GetFileName(fileName);

            var audioPath = Path.Combine(AUDIO_DIR, fileName);

            if (!System.IO.File.Exists(audioPath))
                return NotFound();

            return PhysicalFile(audioPath, "audio/mp3",enableRangeProcessing:true);
        }

        public HomeController(IDatastarService datastarService, ISseChannel chan, IViewRenderService renderService)
        {
            _datastarService = datastarService;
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
            var tempFiles = new List<string>();
            var playlistParams = await _datastarService.ReadSignalsAsync<PlayListParams>();

            try
            {
               ProcessPlaylist(tok, playlistParams);
            }
            
            catch (OperationCanceledException)
            {
                Console.WriteLine("Operation was canceled.");
            }

            catch (YoutubeExplodeException)
            {
                Index(playlistParams);
                
                throw;
            }
            finally
            {
                //foreach (var file in tempFiles)
                //{

                //    try
                //    {
                //        if (System.IO.File.Exists(file))
                //        {
                //            System.IO.File.Delete(file);
                //            Console.WriteLine("File deleted.");
                //        }
                //        else
                //        {
                //            Console.WriteLine("File not found.");
                //        }
                //    }
                //    catch (Exception)
                //    {

                //    }
                //}
            }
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
               await _chan.Chan.Writer.WriteAsync(new JSFragment { S =  "document.getElementById('player').play()" });

            }
            return Accepted();
        }

        private async Task SetPlaybackRate(PlayListParams playlistParams)
        {
            playlistParams.PlaybackRate = (double)playlistParams.PlaylistDurationMinutes / (playlistParams?.MinutesToFinish ?? playlistParams.PlaylistDurationMinutes);

            await _chan.Chan.Writer.WriteAsync(new JSFragment { S = $"document.getElementById('player').playbackRate={playlistParams.PlaybackRate}" });
            await UpdateUiAsync(playlistParams);
        }

        private async Task ProcessPlaylist(CancellationToken tok, PlayListParams? playlistParams)
        {
            playlistParams.PlaylistDurationMinutes = 0;
            playlistParams.CurrentIndex = 0;
            playlistParams.IdsToPlay.Clear();
            Directory.CreateDirectory(AUDIO_DIR);
            System.IO.DirectoryInfo di = new DirectoryInfo(AUDIO_DIR);

            foreach (FileInfo file in di.GetFiles())
            {
                file.Delete();
            }
            foreach (DirectoryInfo dir in di.GetDirectories())
            {
                dir.Delete(true);
            }
            if (tok.IsCancellationRequested)
            {
                return;
            }
            var ytdl = new YoutubeDL();
            // set the path of yt-dlp and FFmpeg if they're not in PATH or current directory
            ytdl.YoutubeDLPath = YTDLP;
            ytdl.FFmpegPath = FFMPEG;
            // optional: set a different download folder
            ytdl.OutputFolder = AUDIO_DIR;
            ytdl.OutputFileTemplate = "%(id)s";
            //_datastarService.PatchSignalsAsync(new { playlistParams.DowloadProgress });

            var playlistData = ytdl.RunVideoDataFetch(playlistParams.Url).Result.Data.Entries;
            playlistParams.IdsToPlay = [.. playlistData.Select(d => $"{d.ID}.mp3")];
            playlistParams.PlaylistDurationMinutes = (int)playlistData.Sum(d => (d?.Duration??0) / 60);
            if (tok.IsCancellationRequested)
            {
                return;
            }
            //for (int i = 0; i < playlistData.Length; i++)
            //{
            //    int currentIndex = i;   

            //    YoutubeDLSharp.Metadata.VideoData? entry = playlistData[currentIndex];
            //    playlistParams.IdsToPlay.Add($"{entry.ID}.mp3");
            //   playlistParams.PlaylistDurationMinutes += (int)(entry.Duration/60);
            //    //var progress = new Progress<DownloadProgress>(p => Console.WriteLine($"prog {p.Progress}"));

            //    var progress = new Progress<DownloadProgress>( p =>
            //    {
            //        //int overallProgress = (int)(p.Progress * 100.0/playlistData.Length+ (double)(i  / (playlistData.Length-1))*100);
            //        double overallProgress = (currentIndex + p.Progress) / (double)playlistData.Length;
            //        int overallProgressPercent = (int)(overallProgress * 100);
            //        Console.WriteLine($"prog {p.Progress} {overallProgressPercent} ");
            //        playlistParams.DowloadProgress = overallProgressPercent;
            //        _ = UpdateUiAsync(playlistParams);

            //    });

            //    await ytdl.RunAudioDownload(entry.Url, format: YoutubeDLSharp.Options.AudioConversionFormat.Mp3, ct: tok, progress: progress);


            //}
            var progresses = new double[playlistData.Length];
            double lastOverall = 0;

            var tasks = playlistData
                .Select((item, index) =>
                {
                    var progress = new Progress<DownloadProgress>(p =>
                    {
                        progresses[index] = p.Progress;

                        double overall = progresses.Average();

                        if (overall <= lastOverall)
                            return;

                        lastOverall = overall;

                        int percent = (int)Math.Round(overall * 100);

                        playlistParams.DowloadProgress = percent;
                        _ = UpdateUiAsync(playlistParams);
                    });

                    return Task.Run(async () =>
                    {
                        await ytdl.RunAudioDownload(
                            item.Url,
                            format: YoutubeDLSharp.Options.AudioConversionFormat.Mp3,
                            ct: tok,
                            progress: progress);

                        progresses[index] = 1.0;

                        double overall = progresses.Average();
                        int percent = (int)Math.Round(overall * 100);

                        playlistParams.DowloadProgress = percent;
                        _ = UpdateUiAsync(playlistParams);
                    });
                })
                .ToArray();

            await Task.WhenAll(tasks);

            playlistParams.DowloadProgress = 100;
            playlistParams.Valid = true;
            playlistParams.ReadyToPlay = true;
            await UpdateUiAsync(playlistParams);
            await SetPlaybackRate(playlistParams);
            //using (FileSystemWatcher watcher = new FileSystemWatcher())
            //{
            //    watcher.Path = pathToWatch;

            //    // Watch for changes in LastWrite times, and the renaming of files or directories
            //    watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.DirectoryName;

            //    // Watch for all files or specify a filter, e.g., "*.txt"
            //    watcher.Filter = "*.mp3";

            //    // Add event handlers
            //    watcher.Created += VideoDownloaded;

            //    // Begin watching
            //    watcher.EnableRaisingEvents = true;

            //    Console.WriteLine($"Monitoring changes in {pathToWatch}. Press 'q' to quit.");
            //    while (Console.Read() != 'q') ;
            //}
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