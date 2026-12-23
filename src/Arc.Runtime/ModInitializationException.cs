using System;

namespace Arc;

internal sealed class ModInitializationException : Exception
{
    public ModInitializationException(string operation, Exception cause)
        : base(operation + ": " + cause.Message, cause)
    {
    }
}
