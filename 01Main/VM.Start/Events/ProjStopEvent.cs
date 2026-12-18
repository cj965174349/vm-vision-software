using EventMgrLib;
using VM.Start.Models;

namespace VM.Start.Events
{
    public class ProjStopEvent : PubSubEvent { }
    
    // Project 单次执行完毕时间
    public class ProjDoneEvent : PubSubEvent<ProjectInfo>
    {
    }
    
}
