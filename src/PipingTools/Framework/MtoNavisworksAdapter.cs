using System;
using Autodesk.Navisworks.Api;
using PipingTools.Tools;

namespace PipingTools.Framework
{
    /// <summary>Reads the existing MTO property mappings through the shared AVEVA helpers.
    /// Call ResetCache once before reading a scope. Navisworks access stays on its owning thread.</summary>
    public static class MtoNavisworksAdapter
    {
        public static void ResetCache() { NwProps.ResetCache(); Aveva.ResetCache(); }

        public static MtoCore.Options CoreOptions(MtoTool.Opt options)
        {
            return new MtoCore.Options { PipeTypes = options.PipeTypes, SkipTypes = options.SkipTypes,
                PipingOnly = options.PipingOnly, CodeAsDesc = options.CodeAsDesc, BoxLength = options.BoxLength, LenDiv = options.LenDiv };
        }

        public static MtoCore.Input Read(ModelItem item, MtoTool.Opt options)
        {
            return Read(item, options, false);
        }

        /// <summary>Opt-in reading of unknown/non-AVEVA components for the live counter.</summary>
        public static MtoCore.Input Read(ModelItem item, MtoTool.Opt options, bool includeMissingType)
        {
            var input = new MtoCore.Input { Source = item };
            input.ExcludedFile = !string.IsNullOrEmpty(options.ExcludeFile) && NwProps.InFileLike(item, options.ExcludeFile);
            if (input.ExcludedFile) return input;
            input.Line = Aveva.Clean(NwProps.Value(item, options.LineKey, true));
            // Keep the original short circuits: don't read properties/geometry on excluded parts.
            if (options.PipingOnly && input.Line.Length == 0) return input;
            input.Type = Aveva.ItemType(item, options.TypeKey);
            if ((!includeMissingType && input.Type.Length == 0) || options.SkipTypes.Contains(input.Type)) return input;
            string spre = Aveva.Val(item, options.SpreKey);
            input.Description = Aveva.Val(item, options.DescKey);
            if (input.Description.Length == 0 && options.CodeAsDesc) input.CatalogueCode = Aveva.SpecLeaf(spre);
            input.Size = Aveva.Size(item, options.SizeKey, options.BranchBore);
            input.Spec = Aveva.Spec(item, options.SpreKey, options.PspeKey);
            if (options.PipeTypes.Contains(input.Type))
            {
                input.Length = Aveva.Num(Aveva.Val(item, options.LenKey));
                if ((double.IsNaN(input.Length) || input.Length <= 0) && options.BoxLength) input.BoxMetres = Aveva.BoxLength(item);
            }
            return input;
        }
    }
}
