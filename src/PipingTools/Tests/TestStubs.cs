using System;
namespace PipingTools.Framework
{
    public sealed class PtProgress : IDisposable
    {
        public static int CancelAt = int.MaxValue;
        private int _step;
        public PtProgress(string title, int count) { }
        public bool Step() { return ++_step < CancelAt; }
        public void Dispose() { }
    }
}
namespace PipingTools.Tools
{
    public static class SpecBoreCheckTool
    {
        // Unchanged forwarding helper in LineTools.cs; no sorting behavior substituted.
        public static double Num(string v) { double d = Framework.Aveva.Num(v); return double.IsNaN(d) ? double.MaxValue : d; }
    }
}
