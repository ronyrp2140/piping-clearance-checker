using System;

namespace PipingTools.Framework
{
    /// <summary>
    /// One button / one tool in the Piping Tools suite. Implement this in any assembly
    /// named PipingTools.*.dll placed next to PipingTools.dll and it is discovered automatically
    /// (shown in Tool Launcher). Give it a ribbon button by adding a [Command] + XAML entry
    /// (see ADDING_A_PLUGIN.md).
    /// </summary>
    public interface ITool
    {
        /// <summary>Stable id, also the ribbon command id, e.g. "PT_PropExport".</summary>
        string Id { get; }
        string Title { get; }
        string Group { get; }
        string Description { get; }
        /// <summary>False hides/greys the tool (e.g. Clash tool on Simulate).</summary>
        bool IsAvailable { get; }
        void Run();
    }

    /// <summary>Base class with sensible defaults.</summary>
    public abstract class ToolBase : ITool
    {
        public abstract string Id { get; }
        public abstract string Title { get; }
        public abstract string Group { get; }
        public abstract string Description { get; }
        public virtual bool IsAvailable { get { return true; } }
        public abstract void Run();
    }
}
