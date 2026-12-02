// Records and init-only setters compile to calls on System.Runtime.CompilerServices.IsExternalInit,
// which does not exist on netstandard2.0. This internal polyfill supplies the marker type so the
// gemstone/geometry domain can use immutable records on every target framework.
#if !NET5_0_OR_GREATER
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit
    {
    }
}
#endif
