using System;

namespace Specimens.Core;

public static class CoreInputs
{
    public static (DateTime Time, Guid Id, string Region) Read() =>
        (DateTime.UtcNow, Guid.NewGuid(), Environment.GetEnvironmentVariable("REGION") ?? string.Empty);
}
