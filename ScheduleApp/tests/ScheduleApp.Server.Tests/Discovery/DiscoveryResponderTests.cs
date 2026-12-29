using System.Text;
using AwesomeAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.Server.Discovery;
using ScheduleApp.Setup.Servers;

namespace ScheduleApp.Server.Tests.Discovery;

/// <summary>DiscoveryResponder: the question it answers, its answer, and when it answers at all (docs/adr/0026).</summary>
public class DiscoveryResponderTests
{
    [Test]
    public void Setups_question_is_the_one_answered()
    {
        DiscoveryResponder.IsQuestion(DiscoveryMessage.Request()).Should().BeTrue();
    }

    [Test]
    public void A_short_a_long_or_a_foreign_question_isnt()
    {
        var question = DiscoveryMessage.Request();
        var other = (byte[])question.Clone();
        other[12] = (byte)'2';

        DiscoveryResponder.IsQuestion(question[..14]).Should().BeFalse();
        DiscoveryResponder.IsQuestion([.. question, 0]).Should().BeFalse();
        DiscoveryResponder.IsQuestion(other).Should().BeFalse();
        DiscoveryResponder.IsQuestion(new byte[256]).Should().BeFalse();
    }

    [Test]
    public void The_answer_names_the_pc_and_https_port_as_setup_reads_them_and_is_smaller_than_the_question()
    {
        var answer = DiscoveryResponder.Answer("OFFICE-PC", 5294);

        Encoding.ASCII.GetString(answer).Should().Be("ScheduleApp!1\npc=OFFICE-PC\nport=5294\n");
        DiscoveryMessage.ParseAnswer(answer, answer.Length).Should().Be(("OFFICE-PC", 5294));
        answer.Length.Should().BeLessThan(DiscoveryMessage.RequestLength);
    }

    [Test]
    public async Task Run_as_anything_but_the_service_it_answers_nothing()
    {
        await using var app = ServerHost.Build([], builder =>
        {
            builder.WebHost.UseTestServer();
            builder.Configuration["ConnectionStrings:Default"] = "Host=localhost;Database=unused;Username=unused";
        });
        await app.StartAsync(TestContext.Current!.Execution.CancellationToken);

        var listening = () => app.Services.GetRequiredService<DiscoveryResponder>().Listening.WaitAsync(TimeSpan.FromSeconds(10));

        await listening.Should().ThrowAsync<TaskCanceledException>();
    }
}
