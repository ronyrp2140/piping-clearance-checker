using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PipingTools.Framework
{
    /// <summary>Writes CSV row by row (no big string in memory) - safe for 50k+ parts.</summary>
    public sealed class CsvStream : IDisposable
    {
        readonly StreamWriter _w;
        public int Rows { get; private set; }
        public CsvStream(string path, IList<string> headers)
        {
            _w = new StreamWriter(path, false, new UTF8Encoding(true), 1 << 16);
            var h = new List<string>();
            foreach (var x in headers) h.Add((x ?? "").Replace("*Piping : ", "").Replace("*Piping|", ""));
            Row(h); Rows = 0;
        }
        public void Row(IList<string> cells)
        {
            for (int i = 0; i < cells.Count; i++) { if (i > 0) _w.Write(','); _w.Write(Csv.Esc(cells[i])); }
            _w.Write("\r\n");
            Rows++;
        }
        public void Dispose() { _w.Dispose(); }
    }

    /// <summary>Navisworks progress bar with Cancel. Use: using (var p = new PtProgress("Export", n)) { if (!p.Step()) break; }</summary>
    public sealed class PtProgress : IDisposable
    {
        readonly Autodesk.Navisworks.Api.Progress _p;
        readonly int _total; int _i;
        public bool Cancelled { get; private set; }
        public PtProgress(string title, int total)
        {
            _total = Math.Max(1, total);
            try { _p = Autodesk.Navisworks.Api.Application.BeginProgress(title); } catch { _p = null; }
        }
        /// <summary>Call once per item. Returns false when the user pressed Cancel.</summary>
        public bool Step()
        {
            _i++;
            if (_p != null && (_i % 250 == 0 || _i == _total))
            {
                try { if (!_p.Update(Math.Min(1.0, (double)_i / _total))) Cancelled = true; } catch { }
            }
            return !Cancelled;
        }
        public void Dispose() { if (_p != null) try { Autodesk.Navisworks.Api.Application.EndProgress(); } catch { } }
    }
}
