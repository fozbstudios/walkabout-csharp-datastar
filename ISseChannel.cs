using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Walkabout.Models;

namespace Walkabout
{
    public interface ISseChannel
    {
        Channel<object> Chan { get; }
        int totalTime { get; set; }
        List<VideoInfo> videoInfos { get;  }

    }
}