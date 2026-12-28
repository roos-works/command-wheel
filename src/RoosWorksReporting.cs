using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CommandWiel;

internal enum SendResult { Sent, TooMany, Refused, Unavailable }

/// <summary>
/// Alles wat de app naar roos-works.com stuurt, gaat hierlangs. Bevat niets van deze ene app, zodat een volgende app hetzelfde bestand kan gebruiken.
/// </summary>
internal sealed class RoosWorksReporting(string app, string version, string os) : IDisposable
{
    /// <summary>Een release gebruikt het echte adres, een ontwikkelversie het testadres. Nooit andersom: tests horen niet in de echte cijfers.</summary>
#if DEBUG
    internal const string BuildAddress = "https://api-test.roos-works.com";
#else
    internal const string BuildAddress = "https://api.roos-works.com";
#endif

    /// <summary>Alleen tests veranderen dit, naar een ontvanger op deze pc.</summary>
    internal static Uri Address = new(BuildAddress);

    internal TimeSpan Interval { get; init; } = TimeSpan.FromHours(24);
    /// <summary>Kijkt elke 10 minuten op de klok in plaats van 24 uur te wachten: dan maakt slaapstand niet uit.</summary>
    internal TimeSpan Tick { get; init; } = TimeSpan.FromMinutes(10);

    readonly HttpClient _http = new(new SocketsHttpHandler { AllowAutoRedirect = false, DefaultProxyCredentials = CredentialCache.DefaultCredentials })
    {
        Timeout = TimeSpan.FromSeconds(10),
    };
    CancellationTokenSource? _stop;

    /// <summary>Meteen een bericht en daarna elke 24 uur, op de achtergrond. Alleen aanroepen als de gebruiker akkoord is.</summary>
    public void StartCheckins(Guid install)
    {
        if (_stop != null) return;
        _stop = new CancellationTokenSource();
        var off = _stop.Token;
        _ = Task.Run(() => RunAsync(install, off));
    }

    public void StopCheckins() { _stop?.Cancel(); _stop = null; }

    async Task RunAsync(Guid install, CancellationToken off)
    {
        try
        {
            using var timer = new PeriodicTimer(Tick);
            DateTime? last = null;
            do
            {
                if (last != null && DateTime.UtcNow - last < Interval) continue;
                last = DateTime.UtcNow; // ook als het mislukt: niet opnieuw proberen, het volgende bericht komt vanzelf
                await SendAsync("/v1/checkin", new { app, install, version, os }, off);
            } while (await timer.WaitForNextTickAsync(off));
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Alleen vanuit de knop Versturen. Eén poging.</summary>
    public Task<SendResult> SendBugReportAsync(string text, CancellationToken cancel = default) =>
        SendAsync("/v1/bugreport", new { app, version, os, text }, cancel);

    async Task<SendResult> SendAsync(string path, object message, CancellationToken cancel)
    {
        try
        {
            using var answer = await _http.PostAsJsonAsync(new Uri(Address, path), message, cancel);
            return (int)answer.StatusCode switch
            {
                204 => SendResult.Sent,
                429 => SendResult.TooMany,
                >= 400 and < 500 => SendResult.Refused, // fout in de app
                _ => SendResult.Unavailable,
            };
        }
        catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException && !cancel.IsCancellationRequested) { return SendResult.Unavailable; }
    }

    public void Dispose() { StopCheckins(); _http.Dispose(); }
}
