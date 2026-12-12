using System.Threading.Channels;

internal sealed class WorkerPool(ILogger<WorkerPool> logger) : BackgroundService
{
    private readonly Channel<WorkerProcess> ready = Channel.CreateBounded<WorkerProcess>(
        new BoundedChannelOptions(2) { SingleWriter = true });

    internal static WorkerReply Unavailable { get; } =
        new(Problem: new Diagnostic("KS0001", "The execution service could not prepare a worker in time."));

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        try
        {
            while (await ready.Writer.WaitToWriteAsync(stopping))
            {
                WorkerProcess worker = null;
                try
                {
                    worker = new WorkerProcess(prewarm: true);
                    await worker.WaitForReady(stopping);
                    if (ready.Writer.TryWrite(worker))
                        worker = null;
                }
                catch (Exception error) when (!stopping.IsCancellationRequested)
                {
                    logger.LogWarning(error, "Could not prepare a KScript worker");
                    await Task.Delay(500, stopping);
                }
                finally { worker?.Dispose(); }
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
        finally
        {
            ready.Writer.TryComplete();
            while (ready.Reader.TryRead(out var worker))
                worker.Dispose();
        }
    }

    // A worker exits after one inspect/run request or one debug session.
    internal async Task<WorkerProcess> Rent(CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        while (ready.Reader.TryRead(out var worker))
        {
            if (worker.IsAlive)
                return worker;
            worker.Dispose();
        }

        WorkerProcess cold = null;
        try
        {
            cold = new WorkerProcess();
            await cold.WaitForReady(cancellation);
            var started = cold;
            cold = null;
            return started;
        }
        catch (Exception error) when (!cancellation.IsCancellationRequested)
        {
            logger.LogWarning(error, "Could not start a KScript worker");
            return null;
        }
        finally { cold?.Dispose(); }
    }

    internal async Task<WorkerReply> Send(WorkspaceRequest request, CancellationToken cancellation)
    {
        using var worker = await Rent(cancellation);
        return worker == null ? Unavailable : await worker.Send(request, cancellation);
    }
}
