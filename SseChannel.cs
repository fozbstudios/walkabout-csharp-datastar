using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Walkabout.Models;

namespace Walkabout
{
    public class SseChannel : ISseChannel
    {
        public Channel<object> Chan
        {
            get
            {
                field ??= Channel.CreateUnbounded<object>();
                return field;
            }
        }

        public int totalTime { get; set; }
        public List<VideoInfo> videoInfos
        {
            get
            {
                field ??= new List<VideoInfo>();
                return field;
            }
        }
    }
}