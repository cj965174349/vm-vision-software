using EventMgrLib;
using VM.Start.ViewModels;
using VM.Start.ViewModels.SolutionList;

namespace VM.Start.Events
{
    public class NewSolutionEvent : PubSubEvent
    {
    }

    public class LoadSolutionEvent : PubSubEvent<ProjectModel>
    {
        
    }
}
