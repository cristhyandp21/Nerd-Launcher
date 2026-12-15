using NerdLauncher.Core;
using Xunit;

namespace NerdLauncher.Core.Tests;

public class SelfTests
{
    public static IEnumerable<object[]> Cases() => SelfTest.All.Select(t => new object[] { t.Name });

    [Theory]
    [MemberData(nameof(Cases))]
    public void Autoteste(string name) => SelfTest.All.Single(t => t.Name == name).Run();
}
