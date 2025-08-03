using OpenTelemetry;
using OpenTelemetry.Logs;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MyCompany.Observability.Services;
using MyCompany.Observability.Configuration;

namespace MyCompany.Observability.Processor
{
    internal sealed class MyRedactionProcessor : BaseProcessor<LogRecord>
    {
        private readonly IRedactionService _redactionService;

        public MyRedactionProcessor(IRedactionService redactionService)
        {
            _redactionService = redactionService ?? throw new System.ArgumentNullException(nameof(redactionService));
        }
        public override void OnStart(LogRecord logRecord)
        {
            
            // Redact log attributes
            if (logRecord.Attributes != null)
            {
                logRecord.Attributes = new RedactionEnumerator(logRecord.Attributes, _redactionService);
            }
            
            // Try to redact the LogRecord's formatted message using reflection
            var logRecordType = logRecord.GetType();
            
            // Redact the log message body/formatted message
            if (logRecord.Body != null)
            {
                var originalMessage = logRecord.Body.ToString();
                if (!string.IsNullOrEmpty(originalMessage))
                {
                    
                    // Try to detect if the content looks like JSON
                    var contentType = "text/plain";
                    if (originalMessage.TrimStart().StartsWith("{") || originalMessage.TrimStart().StartsWith("["))
                    {
                        contentType = "application/json";
                    }
                    
                    var redactedMessage = _redactionService.RedactSensitiveData(originalMessage, contentType);
                    if (redactedMessage != originalMessage)
                    {
                        
                        // Try to set the Body property using reflection
                        try
                        {
                            var bodyProperty = logRecordType.GetProperty("Body", BindingFlags.Public | BindingFlags.Instance);
                            if (bodyProperty != null && bodyProperty.CanWrite)
                            {
                                bodyProperty.SetValue(logRecord, redactedMessage);
                            }
                            else
                            {
                                // Try to find backing field
                                var bodyField = logRecordType.GetField("_body", BindingFlags.NonPublic | BindingFlags.Instance) ??
                                               logRecordType.GetField("body", BindingFlags.NonPublic | BindingFlags.Instance);
                                if (bodyField != null)
                                {
                                    bodyField.SetValue(logRecord, redactedMessage);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                        }
                    }
                    else
                    {
                    }
                }
            }
            
            // Also check FormattedMessage property if available (some logging providers use this)
            if (logRecord.FormattedMessage != null)
            {
                var originalFormatted = logRecord.FormattedMessage;
                if (!string.IsNullOrEmpty(originalFormatted))
                {
                    var redactedFormatted = _redactionService.RedactSensitiveData(originalFormatted, "text/plain");
                    if (redactedFormatted != originalFormatted)
                    {
                        // Try to set FormattedMessage using reflection
                        try 
                        {
                            var formattedProperty = logRecordType.GetProperty("FormattedMessage", BindingFlags.Public | BindingFlags.Instance);
                            if (formattedProperty != null && formattedProperty.CanWrite)
                            {
                                formattedProperty.SetValue(logRecord, redactedFormatted);
                            }
                            else
                            {
                                // Try to find backing field
                                var formattedField = logRecordType.GetField("_formattedMessage", BindingFlags.NonPublic | BindingFlags.Instance) ??
                                                    logRecordType.GetField("formattedMessage", BindingFlags.NonPublic | BindingFlags.Instance);
                                if (formattedField != null)
                                {
                                    formattedField.SetValue(logRecord, redactedFormatted);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                        }
                    }
                }
            }
            
            base.OnStart(logRecord);
        }

        internal sealed class RedactionEnumerator : IReadOnlyList<KeyValuePair<string, object?>>
        {
            private readonly IReadOnlyList<KeyValuePair<string, object?>> state;
            private readonly IRedactionService _redactionService;

            public RedactionEnumerator(IReadOnlyList<KeyValuePair<string, object?>> state, IRedactionService redactionService)
            {
                this.state = state;
                _redactionService = redactionService;
            }

            public int Count => this.state.Count;

            public KeyValuePair<string, object?> this[int index]
            {
                get
                {
                    var item = this.state[index];
                    var entryVal = item.Value?.ToString();

                    if (!string.IsNullOrEmpty(entryVal))
                    {
                        // Use RedactionService to check if the key or value should be redacted
                        // Use text/plain for log attributes since they're usually not JSON
                        var redactedValue = _redactionService.RedactSensitiveData(entryVal!, "text/plain");
                        if (redactedValue != entryVal)
                        {
                            return new KeyValuePair<string, object?>(item.Key, redactedValue);
                        }
                    }
                    
                    return item;
                }
            }

            public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
            {
                for (var i = 0; i < this.Count; i++)
                {
                    yield return this[i];
                }
            }

            IEnumerator IEnumerable.GetEnumerator()
            {
                return this.GetEnumerator();
            }
        }
    }
}
