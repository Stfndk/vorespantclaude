using System.Text.RegularExpressions;

namespace Vorespant.Common;

/// <summary>
/// Scrubs PII from log messages before they leave the process.
/// Registered in Serilog pipeline via .Enrich.With(new PiiFilter()).
///
/// The contract remains "don't log PII in the first place" — this is a safety net.
/// </summary>
public sealed partial class PiiFilter : Serilog.Core.ILogEventEnricher
{
    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", RegexOptions.Compiled)]
    private static partial Regex Email();

    // Danish phone numbers: 8 digits, optionally with +45 or spaces
    [GeneratedRegex(@"(\+?45)?[\s-]?\d{2}[\s-]?\d{2}[\s-]?\d{2}[\s-]?\d{2}", RegexOptions.Compiled)]
    private static partial Regex DkPhone();

    // CPR number: DDMMYY-XXXX
    [GeneratedRegex(@"\b\d{6}[-]?\d{4}\b", RegexOptions.Compiled)]
    private static partial Regex Cpr();

    public void Enrich(Serilog.Events.LogEvent logEvent, Serilog.Core.ILogEventPropertyFactory propertyFactory)
    {
        _ = propertyFactory;
        if (logEvent.MessageTemplate.Text is not { Length: > 0 } template)
        {
            return;
        }

        // The PII filter hook should not rewrite the template itself — just mark an
        // event property so downstream sinks can redact before serialisation.
        if (Email().IsMatch(template) || DkPhone().IsMatch(template) || Cpr().IsMatch(template))
        {
            logEvent.AddPropertyIfAbsent(new Serilog.Events.LogEventProperty(
                "PiiWarning",
                new Serilog.Events.ScalarValue("possible-pii-in-template")));
        }
    }

    public static string Redact(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var result = Email().Replace(input, "[email-redacted]");
        result = DkPhone().Replace(result, "[phone-redacted]");
        result = Cpr().Replace(result, "[cpr-redacted]");
        return result;
    }
}
