using Xunit;

namespace WaptInventory.Infrastructure.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EnvironmentVariableTestCollection
{
    public const string Name = "Environment variable sensitive tests";
}