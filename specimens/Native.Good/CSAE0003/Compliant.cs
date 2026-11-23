using System;

namespace Specimens.Core
{
    public sealed record Inputs(DateTime Time, Guid Id);

    public static class Decisions
    {
        public static DateTime Expiry(Inputs inputs) => inputs.Time.AddDays(1);
    }
}

namespace Specimens.Core.Adapters
{
    public static class InputReader
    {
        public static Inputs Read() => new(DateTime.UtcNow, Guid.NewGuid());
    }
}
