using System;
using NATS.Client.Core;
using openrmf_msg_controls.Classes;
using Xunit;

namespace tests.Classes;

public class RecordGeneratorTests
{
    [Fact]
    public void GetNATSOptions_ConfiguresConnectionAndReconnects()
    {
        var options = RecordGenerator.GetNATSOptions();

        Assert.Equal(Environment.GetEnvironmentVariable("NATSSERVERURL") ?? NatsOpts.Default.Url, options.Url);
        Assert.Equal("openrmf-msg-controls", options.Name);
        Assert.Equal(-1, options.MaxReconnectRetry);
        Assert.Equal(TimeSpan.FromSeconds(2), options.ReconnectWaitMin);
        Assert.Equal(TimeSpan.FromSeconds(2), options.ReconnectWaitMax);
        Assert.Equal(TimeSpan.Zero, options.ReconnectJitter);
    }
}
