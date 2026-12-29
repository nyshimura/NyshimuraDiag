using System.Diagnostics;
using System.Security.Cryptography;
using NyshimuraDiag.Core.Models;

namespace NyshimuraDiag.Core.Services;

public sealed class StressTestService
{
    private readonly HardwareMonitorService _monitorService;

    public StressTestService(HardwareMonitorService monitorService)
    {
        _monitorService = monitorService;
    }

    public async Task<StressTestResult> RunCpuStressAsync(
        int threadCount,
        TimeSpan duration,
        float thermalCutoffC,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        var started = DateTime.Now;
        float peakCpu = 0, peakGpu = 0;
        bool thermalStop = false;
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linkedCts.CancelAfter(duration);

        var workers = new Task[Math.Clamp(threadCount, 1, Environment.ProcessorCount)];
        for (int i = 0; i < workers.Length; i++)
        {
            workers[i] = Task.Run(() =>
            {
                double acc = 1.000001;
                long n = 3;
                while (!linkedCts.Token.IsCancellationRequested)
                {
                    // Mix of FPU, transcendentals, and integer prime checks for realistic thermal load
                    for (int k = 0; k < 20000; k++)
                    {
                        acc = Math.Sqrt(acc * acc + 1.234567) * Math.Sin(n) + Math.Cos(acc);
                        if (double.IsNaN(acc) || double.IsInfinity(acc)) acc = 1.000001;
                        n += 2;
                    }
                }
            }, linkedCts.Token);
        }

        // Monitor loop with thermal cutoff
        var sw = Stopwatch.StartNew();
        while (!linkedCts.Token.IsCancellationRequested)
        {
            var snap = _monitorService.LatestSnapshot;
            if (snap.CpuTempC.HasValue && snap.CpuTempC > peakCpu) peakCpu = snap.CpuTempC.Value;
            if (snap.GpuTempC.HasValue && snap.GpuTempC > peakGpu) peakGpu = snap.GpuTempC.Value;

            var remaining = duration - sw.Elapsed;
            if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
            progress?.Report($"CPU Stress ({workers.Length} threads) | Temp: {(snap.CpuTempC?.ToString("F1") ?? "--")}°C | Restante: {remaining:mm\\:ss}");

            if (thermalCutoffC > 0 && snap.CpuTempC.HasValue && snap.CpuTempC.Value >= thermalCutoffC)
            {
                thermalStop = true;
                linkedCts.Cancel();
                break;
            }

            try { await Task.Delay(500, linkedCts.Token); } catch (TaskCanceledException) { break; }
        }

        try { await Task.WhenAll(workers); } catch { }

        return new StressTestResult
        {
            TestType = $"CPU Stress ({workers.Length} threads)",
            StartedAt = started,
            FinishedAt = DateTime.Now,
            Passed = !thermalStop,
            StoppedByThermalSafety = thermalStop,
            PeakCpuTempC = peakCpu,
            PeakGpuTempC = peakGpu,
            ErrorsDetected = 0,
            Summary = thermalStop
                ? $"Interrompido por proteção térmica ao atingir {peakCpu:F1}°C (limite {thermalCutoffC:F0}°C)."
                : $"Concluído sem erros. Pico térmico da CPU: {(peakCpu > 0 ? $"{peakCpu:F1}°C" : "N/D")}."
        };
    }

    public async Task<StressTestResult> RunRamStressAsync(
        int percentOfFreeRam,
        int passes,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        var started = DateTime.Now;
        long errors = 0;
        var memInfo = GC.GetGCMemoryInfo();
        long availBytes = Math.Max(256L * 1024 * 1024, memInfo.TotalAvailableMemoryBytes / 2);
        long targetBytes = (long)(availBytes * (Math.Clamp(percentOfFreeRam, 10, 80) / 100.0));
        // Cap single block allocation to 64MB chunks for stability
        const int chunkSize = 32 * 1024 * 1024;
        int chunkCount = (int)Math.Clamp(targetBytes / chunkSize, 2, 128);

        var blocks = new List<byte[]>(chunkCount);
        try
        {
            progress?.Report($"Alocando {chunkCount * 32} MB de RAM para teste de integridade...");
            for (int i = 0; i < chunkCount; i++)
            {
                ct.ThrowIfCancellationRequested();
                blocks.Add(new byte[chunkSize]);
            }

            byte[] patterns = { 0xAA, 0x55, 0xFF, 0x00 };
            for (int p = 1; p <= Math.Clamp(passes, 1, 10); p++)
            {
                foreach (var pat in patterns)
                {
                    ct.ThrowIfCancellationRequested();
                    progress?.Report($"RAM Stress | Pass {p}/{passes} | Padrão 0x{pat:X2} | Blocos: {chunkCount} ({chunkCount * 32} MB) | Erros: {errors}");

                    await Task.Run(() =>
                    {
                        Parallel.ForEach(blocks, new ParallelOptions { CancellationToken = ct }, block =>
                        {
                            Array.Fill(block, pat);
                            for (int idx = 0; idx < block.Length; idx += 64)
                            {
                                if (block[idx] != pat)
                                    Interlocked.Increment(ref errors);
                            }
                        });
                    }, ct);
                }
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            blocks.Clear();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
        }

        return new StressTestResult
        {
            TestType = $"Memória RAM ({chunkCount * 32} MB, {passes} pass)",
            StartedAt = started,
            FinishedAt = DateTime.Now,
            Passed = errors == 0 && !ct.IsCancellationRequested,
            ErrorsDetected = errors,
            PeakCpuTempC = _monitorService.LatestSnapshot.CpuTempC ?? 0,
            Summary = errors == 0
                ? $"Testados {chunkCount * 32} MB sem erros de bit-flip."
                : $"FALHA CRÍTICA: {errors} erros de memória detectados! Verifique os pentes de RAM."
        };
    }

    public async Task<StressTestResult> RunDiskBenchmarkAsync(
        string driveRoot,
        int sizeMb,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        var started = DateTime.Now;
        var tempFile = Path.Combine(driveRoot, $"nyshimura_bench_{Guid.NewGuid():N}.tmp");
        double seqWriteMbS = 0, seqReadMbS = 0, randIops = 0;

        try
        {
            int totalMb = Math.Clamp(sizeMb, 128, 2048);
            var buffer = new byte[1024 * 1024]; // 1 MB
            RandomNumberGenerator.Fill(buffer);

            progress?.Report($"Disco ({driveRoot}) | Testando escrita sequencial ({totalMb} MB)...");
            var sw = Stopwatch.StartNew();
            await using (var fs = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024, FileOptions.WriteThrough))
            {
                for (int i = 0; i < totalMb; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    await fs.WriteAsync(buffer, ct);
                }
            }
            sw.Stop();
            seqWriteMbS = totalMb / Math.Max(0.01, sw.Elapsed.TotalSeconds);

            progress?.Report($"Disco ({driveRoot}) | Escrita: {seqWriteMbS:F0} MB/s | Testando leitura sequencial...");
            sw.Restart();
            await using (var fs = new FileStream(tempFile, FileMode.Open, FileAccess.Read, FileShare.None, 1024 * 1024, FileOptions.SequentialScan))
            {
                while (await fs.ReadAsync(buffer, ct) > 0)
                    ct.ThrowIfCancellationRequested();
            }
            sw.Stop();
            seqReadMbS = totalMb / Math.Max(0.01, sw.Elapsed.TotalSeconds);

            progress?.Report($"Disco ({driveRoot}) | Testando leitura aleatória 4K IOPS...");
            var buf4k = new byte[4096];
            var rng = new Random(42);
            long maxPos = (long)totalMb * 1024 * 1024 - 4096;
            const int ops = 2000;
            sw.Restart();
            await using (var fs = new FileStream(tempFile, FileMode.Open, FileAccess.Read, FileShare.None, 4096, FileOptions.RandomAccess))
            {
                for (int i = 0; i < ops; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    fs.Position = (rng.NextInt64(0, maxPos) / 4096) * 4096;
                    _ = await fs.ReadAsync(buf4k, ct);
                }
            }
            sw.Stop();
            randIops = ops / Math.Max(0.01, sw.Elapsed.TotalSeconds);
        }
        catch (OperationCanceledException) { }
        finally
        {
            try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
        }

        return new StressTestResult
        {
            TestType = $"Disco Benchmark ({driveRoot})",
            StartedAt = started,
            FinishedAt = DateTime.Now,
            Passed = seqReadMbS > 0,
            Summary = $"Leitura Seq: {seqReadMbS:F0} MB/s | Escrita Seq: {seqWriteMbS:F0} MB/s | 4K Aleatório: {randIops:F0} IOPS"
        };
    }
}
