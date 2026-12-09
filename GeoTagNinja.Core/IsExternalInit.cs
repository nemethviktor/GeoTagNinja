#if NETFRAMEWORK
// Lets records and init-only properties compile for net48 (the type ships with .NET 5 and later, not .NET Framework).
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit
    {
    }
}
#endif
