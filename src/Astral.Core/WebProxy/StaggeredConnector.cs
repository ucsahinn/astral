namespace Astral.Core.WebProxy;

public static class StaggeredConnector
{
    /// <summary>
    /// Adayları kısa aralıklarla paralel dener ve ilk başarılıyı döndürür. Yanıt
    /// vermeyen tek bir adres böylece bütün bağlantı süresini tüketmez.
    /// </summary>
    public static async Task<TConnection> ConnectAsync<TCandidate, TConnection>(
        IReadOnlyList<TCandidate> candidates,
        Func<TCandidate, CancellationToken, Task<TConnection>> connect,
        TimeSpan stagger,
        CancellationToken cancellationToken)
        where TConnection : IDisposable
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(connect);
        if (candidates.Count == 0)
        {
            throw new ArgumentException("En az bir aday gerekir.", nameof(candidates));
        }

        using var attempts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var pending = new List<Task<TConnection>>();
        Exception? lastFailure = null;
        var next = 0;
        try
        {
            while (next < candidates.Count || pending.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Task? delay = null;
                if (next < candidates.Count)
                {
                    pending.Add(connect(candidates[next++], attempts.Token));
                    if (next < candidates.Count)
                    {
                        delay = Task.Delay(stagger, attempts.Token);
                    }
                }

                while (pending.Count > 0)
                {
                    var completed = delay is null
                        ? await Task.WhenAny(pending)
                        : await Task.WhenAny(pending.Append(delay));
                    if (completed == delay)
                    {
                        break;
                    }

                    var attempt = (Task<TConnection>)completed;
                    pending.Remove(attempt);
                    try
                    {
                        return await attempt;
                    }
                    catch (Exception exception)
                        when (!cancellationToken.IsCancellationRequested)
                    {
                        lastFailure = exception;
                        if (delay is not null)
                        {
                            break;
                        }
                    }
                }
            }
        }
        finally
        {
            await attempts.CancelAsync();
            foreach (var attempt in pending)
            {
                _ = attempt.ContinueWith(
                    static task =>
                    {
                        if (task.IsCompletedSuccessfully)
                        {
                            task.Result.Dispose();
                        }
                        else
                        {
                            _ = task.Exception;
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }

        throw new IOException("Hiçbir adrese bağlanılamadı.", lastFailure);
    }
}
