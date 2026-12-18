using System;

namespace VM.Start.ViewModels
{
    public class ControlNode
    {
        public Type Type { get; set; }
        
        public string Name => this.Type.Name;
    }
}
