using System.Reflection;
using System.Text;
using NATS.Client.Core;
using openrmf_msg_controls.Classes;
using Xunit;

namespace tests;

public class ProgramTests
{
    [Theory]
    [InlineData("AC 1", 2)]
    [InlineData("AC.1", 2)]
    [InlineData("AC 1.2", 2)]
    [InlineData("AC-1", -1)]
    [InlineData("", -1)]
    public void GetFirstIndex_ReturnsExpectedIndex(string input, int expected)
    {
        var actual = InvokeGetFirstIndex(input);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void GetFirstIndex_PrioritizesFirstDelimiter()
    {
        var input = "AC.1 2";

        var actual = InvokeGetFirstIndex(input);

        Assert.Equal(2, actual);
        Assert.NotEqual(4, actual);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("AC-1 café", "AC-1 café")]
    public void GetMessageData_DecodesNatsPayload(string input, string expected)
    {
        var assembly = typeof(ControlsLoader).Assembly;
        var programType = assembly.GetType("openrmf_msg_controls.Program", throwOnError: true);
        var method = programType!.GetMethod("GetMessageData", BindingFlags.NonPublic | BindingFlags.Static);
        var message = new NatsMsg<byte[]> { Data = input == null ? null : Encoding.UTF8.GetBytes(input) };

        Assert.NotNull(method);
        Assert.Equal(expected, method!.Invoke(null, [message]));
    }

    private static int InvokeGetFirstIndex(string input)
    {
        var assembly = typeof(ControlsLoader).Assembly;
        var programType = assembly.GetType("openrmf_msg_controls.Program", throwOnError: true);
        var method = programType!.GetMethod("GetFirstIndex", BindingFlags.NonPublic | BindingFlags.Static);

        Assert.NotNull(method);

        return (int)method!.Invoke(null, [input])!;
    }
}