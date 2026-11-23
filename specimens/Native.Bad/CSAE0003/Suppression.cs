using System;

namespace Specimens.Core;

#pragma warning disable CSAE0003
public static class CoreInputs
{
    public static DateTime ReadClock() => DateTime.UtcNow;
}
#pragma warning restore CSAE0003
