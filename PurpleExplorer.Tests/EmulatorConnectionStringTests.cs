namespace PurpleExplorer.Tests;

public class EmulatorConnectionStringTests
{
    [Theory]
    [InlineData("5300", "Endpoint=sb://localhost:5300;UseDevelopmentEmulator=true")]
    [InlineData("5672", "Endpoint=sb://localhost:5672;UseDevelopmentEmulator=true")]
    public void EmulatorPortReplacesExistingPort(string port, string expected)
    {
        Assert.Equal(expected, BaseHelper.NormalizeConnectionString(
            "Endpoint=sb://localhost:9999;UseDevelopmentEmulator=true", port));
    }

    [Fact]
    public void NonEmulatorConnectionStringIsUnchanged()
    {
        const string connection = "Endpoint=sb://localhost:9999;SharedAccessKeyName=key";
        Assert.Equal(connection, BaseHelper.NormalizeConnectionString(connection, "5300"));
        Assert.Equal(string.Empty, BaseHelper.NormalizeConnectionString(null, "5672"));
    }
}
