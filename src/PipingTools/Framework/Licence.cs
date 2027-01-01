namespace PipingTools.Framework
{
    /// <summary>Licence-check hook. STUB ONLY - always allows. Replace Check with a real provider later
    /// (e.g. set Licence.Provider at load time). Nothing is checked or sent anywhere today.</summary>
    public interface ILicenceProvider { bool IsLicensed(string product); }
    public static class Licence
    {
        public static ILicenceProvider Provider = null;  // null = licensing disabled
        public static bool Allowed(string product)
        {
            if (Provider == null) return true;
            try { return Provider.IsLicensed(product); } catch { return true; }
        }
    }
}
