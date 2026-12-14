using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Thinktecture;

/// <summary>
/// Captures the statements that the SQLite bulk operation executor logs. The executor runs its commands directly on the connection,
/// so the statements are visible only in its log messages. The log messages of EF Core commands are ignored.
/// </summary>
internal sealed class BulkStatementCapture : ILoggerProvider
{
   private const string _EXECUTED_PREFIX = "Executed DbCommand (";

   private readonly List<string> _statements = [];

   public IReadOnlyList<string> Statements => _statements;

   public ILogger CreateLogger(string categoryName)
   {
      return categoryName == DbLoggerCategory.Database.Command.Name ? NullLogger.Instance : new StatementLogger(_statements);
   }

   public void Dispose()
   {
   }

   private sealed class StatementLogger(List<string> statements) : ILogger
   {
      public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
      {
         var message = formatter(state, exception);

         if (message.StartsWith(_EXECUTED_PREFIX, StringComparison.Ordinal))
            statements.Add(message[(message.IndexOf('\n', StringComparison.Ordinal) + 1)..]);
      }

      public bool IsEnabled(LogLevel logLevel) => true;

      public IDisposable? BeginScope<TState>(TState state)
         where TState : notnull
      {
         return null;
      }
   }
}
