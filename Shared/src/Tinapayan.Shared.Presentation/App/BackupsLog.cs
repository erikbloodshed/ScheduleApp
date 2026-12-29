using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Services;
using ILogger = Serilog.ILogger;

namespace Tinapayan.Shared.Presentation.App;

/// <summary>The automatic backups' messages in the app's own log.</summary>
public sealed class BackupsLog(ILogger logger) : IBackupsLog
{
    private readonly ILogger _logger = logger.ForContext<AutomaticBackups>();

    public void Information(string message) => _logger.Information("{Message:l}", message);

    public void Warning(string message, Exception? exception = null) => _logger.Warning(exception, "{Message:l}", message);
}
