using Microsoft.Extensions.Logging;

namespace Gwire.Services;

/// <summary>
/// Checks every 60 minutes whether the repository has newer data than the loaded one. <c>Program.cs</c> runs it together
/// with the app.
/// </summary>
/// <param name="gwireParts">Checks the repository.</param>
/// <param name="logger">Logs every failed check.</param>
public class RepositoryUpdateWatcher(GwirePartsService gwireParts, ILogger<RepositoryUpdateWatcher> logger)
{
    /// <summary>
    /// Waits for the first load of the repository and then checks it as long as the app runs. Any exception of a check is
    /// logged and the next one tries it again.
    /// </summary>
    public async Task RunAsync()
    {
        await gwireParts.Loaded;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(60));
        while (await timer.WaitForNextTickAsync())
        {
            try
            {
                await gwireParts.CheckRepositoryUpdateAsync();
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "The repository could not be checked for an update.");
            }
        }
    }
}
