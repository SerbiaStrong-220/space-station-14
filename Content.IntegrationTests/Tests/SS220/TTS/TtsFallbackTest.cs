// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

#nullable enable
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web;
using Content.IntegrationTests.Fixtures;
using Content.Server.SS220.TTS;
using Content.Shared.SS220.CCVars;
using Content.Shared.SS220.TTS;
using Content.Shared.SS220.TTS.Requirements;
using Content.Shared.SS220.TTS.Systems;
using Robust.Shared.Configuration;
using Serilog.Events;
using AudioReference = Content.Server.SS220.TTS.ReferenceCounter<Content.Shared.SS220.TTS.TtsAudioBufferData>.Reference;

namespace Content.IntegrationTests.Tests.SS220.TTS;

[TestFixture]
[TestOf(typeof(TtsSystem))]
public sealed class TtsFallbackTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private static readonly byte[] AudioBytes = [1, 2, 3];

    [Test]
    public async Task FallbackUsesSelectedVoicesAndRespectsProviderLimits()
    {
        var cfg = Server.ResolveDependency<IConfigurationManager>();
        var tts = Server.System<TtsSystem>();

        // Only provider failures are intentional. Unexpected errors in the fallback itself still fail the test.
        Pair.ServerLogHandler.JudgeLog += IsExpectedProviderFailure;
        await Server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars220.TtsEnabled, true);
            cfg.SetCVar(CCVars220.TtsNTTSEnabled, true);
            cfg.SetCVar(CCVars220.TtsHuskey21Enabled, true);
            cfg.SetCVar(CCVars220.TtsSileroEnabled, true);
            cfg.SetCVar(CCVars220.TtsSileroApiToken, "test");
            cfg.SetCVar(CCVars220.TtsUseFFMpegProcessing, false);
            cfg.SetCVar(CCVars220.TtsRequestTimeout, 0.5f);
            cfg.SetCVar(CCVars220.TtsNTTSMaxCache, 0);
            cfg.SetCVar(CCVars220.TtsHuskey21MaxCache, 0);
            cfg.SetCVar(CCVars220.TtsSileroMaxCache, 0);
        });

        var preferences = new TtsVoicePreferences
        {
            [TtsProvider.NTTS] = "father_grigori",
            [TtsProvider.Huskey21] = "Huskey21_cavejohnson",
        };

        foreach (var status in new[] { 400, 429, 500, 503, 504 })
        {
            await CheckConversion(preferences, "Проверка.", TtsProvider.Huskey21,
                [status, 200], ["father_grigori", "cavejohnson"]);
        }

        // A timeout and a successful HTTP response with no audio also trigger fallback.
        await CheckConversion(preferences, "Таймаут.", TtsProvider.Huskey21,
            [-1, 200], ["father_grigori", "cavejohnson"]);
        await CheckConversion(preferences, "Пустой ответ.", TtsProvider.Huskey21,
            [204, 200], ["father_grigori", "cavejohnson"]);

        await CheckConversion(preferences, "Первый работает.", TtsProvider.NTTS,
            [200], ["father_grigori"]);
        await CheckConversion(preferences, "Все недоступны.", null,
            [503, 504], ["father_grigori", "cavejohnson"]);

        await Server.WaitPost(() => cfg.SetCVar(CCVars220.TtsNTTSEnabled, false));
        await CheckConversion(preferences, "Отключённый провайдер.", TtsProvider.Huskey21,
            [200], ["cavejohnson"]);
        await Server.WaitPost(() => cfg.SetCVar(CCVars220.TtsNTTSEnabled, true));

        preferences = new TtsVoicePreferences
        {
            [TtsProvider.Huskey21] = "Huskey21_cavejohnson",
            [TtsProvider.NTTS] = "father_grigori",
        };
        await CheckConversion(preferences, "Обратный порядок.", TtsProvider.NTTS,
            [503, 200], ["cavejohnson", "father_grigori"]);
        await CheckConversion(preferences, new string('а', 400), TtsProvider.Huskey21,
            [200], ["cavejohnson"]);
        await CheckConversion(preferences, new string('а', 401), TtsProvider.NTTS,
            [200], ["father_grigori"]);

        // Invalid JSON throws inside Silero's response handling.
        preferences.Insert(0, TtsProvider.Silero, "Barney");
        await CheckConversion(preferences, "Исключение провайдера.", TtsProvider.Huskey21,
            [200, 200], [null, "cavejohnson"]);

        await Server.WaitAssertion(() =>
        {
            var voices = tts.EnumerateProviderVoices(TtsProvider.Huskey21).ToArray();
            Assert.That(voices, Has.Length.EqualTo(83));
            Assert.That(voices.All(voice => voice.Requirement is null or TtsSexRequirement), Is.True,
                "Huskey21 voices must not require a sponsor tier yet.");
            Assert.That(voices.Single(voice => voice.Speaker == "cavejohnson").LocalizedName,
                Is.EqualTo("Кейв Джонсон"));
            Assert.That(preferences.Select(pair => pair.Key),
                Is.EqualTo(new[] { TtsProvider.Silero, TtsProvider.Huskey21, TtsProvider.NTTS }),
                "Fallback must not rewrite player priorities.");
        });
    }

    [TearDown]
    public void RemoveLogFilter()
    {
        Pair.ServerLogHandler.JudgeLog -= IsExpectedProviderFailure;
    }

    private static bool IsExpectedProviderFailure(string sawmill, LogEvent _)
    {
        return sawmill is "system.ttsntts_handler" or "system.ttshuskey21_handler" or "system.ttssilero_handler";
    }

    private async Task CheckConversion(TtsVoicePreferences preferences, string text, TtsProvider? expectedProvider,
        int[] statuses, string?[] expectedSpeakers)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var address = $"http://127.0.0.1:{((IPEndPoint) listener.LocalEndpoint).Port}/";
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var requestsTask = ServeResponses(listener, statuses, cts.Token);
        var cfg = Server.ResolveDependency<IConfigurationManager>();
        var tts = Server.System<TtsSystem>();
        Task<(AudioReference? Audio, TtsProvider? Provider)> conversion = default!;
        await Server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars220.TtsNTTSApiUrl, address);
            cfg.SetCVar(CCVars220.TtsHuskey21ApiUrl, address);
            cfg.SetCVar(CCVars220.TtsSileroApiUrl, address);
            conversion = tts.ConvertTextToSpeech(text, preferences, TtsKind.Say);
        });

        var watch = Stopwatch.StartNew();
        while (!conversion.IsCompleted && watch.Elapsed < TimeSpan.FromSeconds(15))
        {
            await Pair.RunTicksSync(1);
            await Task.Delay(1, cts.Token);
        }

        Assert.That(conversion.IsCompleted, Is.True, "Conversion did not complete.");
        var result = await conversion;
        using var audio = result.Audio;
        Assert.That(result.Provider, Is.EqualTo(expectedProvider), $"Unexpected provider for: {text}");
        Assert.That(audio.HasValue, Is.EqualTo(expectedProvider.HasValue));
        if (expectedProvider != null)
        {
            Assert.That(audio.TryGetValue(out var buffer), Is.True);
            Assert.That(buffer.Buffer.Take(buffer.Length), Is.EqualTo(AudioBytes));
        }

        var requests = await requestsTask;
        Assert.That(requests, Has.Count.EqualTo(expectedSpeakers.Length));
        for (var i = 0; i < requests.Count; i++)
        {
            var uri = new Uri(address.TrimEnd('/') + requests[i].Split(' ')[1]);
            var query = HttpUtility.ParseQueryString(uri.Query);
            Assert.That(query["speaker"], Is.EqualTo(expectedSpeakers[i]));
            if (query["speaker"] == "cavejohnson")
                Assert.That(query["text"]!.Length, Is.LessThanOrEqualTo(400));
        }
    }

    private static async Task<List<string>> ServeResponses(TcpListener listener, int[] statuses,
        CancellationToken cancellationToken)
    {
        var requests = new List<string>();
        var clients = new List<TcpClient>();
        try
        {
            foreach (var status in statuses)
            {
                var client = await listener.AcceptTcpClientAsync(cancellationToken);
                clients.Add(client);
                var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                requests.Add((await reader.ReadLineAsync(cancellationToken))!);
                while (!string.IsNullOrEmpty(await reader.ReadLineAsync(cancellationToken)))
                {
                }

                // Keep this connection open without replying until the request times out.
                if (status == -1)
                    continue;

                var body = status == 200 ? AudioBytes : [];
                var header = Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 {status} Test\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(header, cancellationToken);
                await stream.WriteAsync(body, cancellationToken);
                client.Dispose();
            }
        }
        finally
        {
            foreach (var client in clients)
                client.Dispose();
        }

        return requests;
    }
}
