using NyshimuraDiag.Core.Models;

namespace NyshimuraDiag.Core.Services;

public sealed class DiagnosticAdvisorService
{
    public List<DiagnosticRecommendation> Analyze(
        SystemOverviewModel overview,
        LiveTelemetrySnapshot telemetry,
        int driverErrors,
        int pendingUpdates,
        int bsodCount,
        IEnumerable<StressTestResult>? stressResults = null)
    {
        var recs = new List<DiagnosticRecommendation>();

        // 1. Storage health & HDD -> SSD upgrade
        foreach (var drive in overview.StorageDrives)
        {
            if (drive.HealthPercent < 65 || drive.Status == "Crítico")
            {
                recs.Add(new DiagnosticRecommendation
                {
                    Priority = "Crítico",
                    Category = "Armazenamento",
                    Title = $"Substituição urgente de disco ({drive.Model})",
                    Detail = $"Saúde S.M.A.R.T. em {drive.HealthPercent}% ({drive.Status}). Alto risco de perda de dados e lentidão severa.",
                    SuggestedAction = "Realizar backup imediato dos dados do cliente e trocar por SSD NVMe/SATA novo."
                });
            }
            else if (drive.MediaType.Contains("HDD", StringComparison.OrdinalIgnoreCase))
            {
                recs.Add(new DiagnosticRecommendation
                {
                    Priority = "Recomendado",
                    Category = "Armazenamento",
                    Title = $"Upgrade de HDD mecânico para SSD ({drive.Model})",
                    Detail = "O sistema ainda utiliza disco rígido mecânico, que é o maior gargalo de desempenho no Windows 10/11.",
                    SuggestedAction = "Oferecer upgrade para SSD SATA ou NVMe (ganho de até 5× na inicialização e abertura de programas)."
                });
            }
        }

        // 2. RAM capacity & Single-Channel detection
        if (overview.TotalRamGb < 8)
        {
            recs.Add(new DiagnosticRecommendation
            {
                Priority = "Crítico",
                Category = "Memória RAM",
                Title = $"Memória RAM insuficiente ({overview.TotalRamGb:F0} GB)",
                Detail = "Menos de 8 GB causa uso constante de paginação em disco e travamentos em navegadores.",
                SuggestedAction = overview.TotalMemorySlots > overview.UsedMemorySlots
                    ? $"Há {overview.TotalMemorySlots - overview.UsedMemorySlots} slot(s) livre(s). Recomendar upgrade para 8 GB ou 16 GB."
                    : "Recomendar substituição do módulo atual por pente de 8 GB ou 16 GB."
            });
        }
        else if (overview.TotalRamGb < 16 && overview.UsedMemorySlots == 1 && overview.TotalMemorySlots >= 2)
        {
            recs.Add(new DiagnosticRecommendation
            {
                Priority = "Otimização",
                Category = "Memória RAM",
                Title = "Memória em Single-Channel com slot livre disponível",
                Detail = $"O equipamento possui {overview.TotalRamGb:F0} GB em apenas 1 slot ({overview.UsedMemorySlots}/{overview.TotalMemorySlots} usados).",
                SuggestedAction = "Adicionar segundo pente idêntico para ativar Dual-Channel (melhora fluidez e gráficos integrados)."
            });
        }

        // 3. Thermal / Cooling analysis
        float maxCpu = Math.Max(telemetry.CpuTempC ?? 0, stressResults?.DefaultIfEmpty().Max(r => r?.PeakCpuTempC ?? 0) ?? 0);
        float maxGpu = Math.Max(telemetry.GpuTempC ?? 0, stressResults?.DefaultIfEmpty().Max(r => r?.PeakGpuTempC ?? 0) ?? 0);

        if (maxCpu >= 88f || maxGpu >= 88f || (stressResults?.Any(r => r.StoppedByThermalSafety) ?? false))
        {
            recs.Add(new DiagnosticRecommendation
            {
                Priority = "Crítico",
                Category = "Refrigeração",
                Title = $"Superaquecimento detectado (CPU: {maxCpu:F0}°C / GPU: {maxGpu:F0}°C)",
                Detail = "Temperaturas acima de 88°C causam Thermal Throttling (queda brusca de desempenho) e reduzem a vida útil do chip.",
                SuggestedAction = "Executar limpeza interna completa, desobstrução de dissipadores/coolers e troca de pasta térmica de alta condutividade."
            });
        }
        else if (maxCpu >= 78f)
        {
            recs.Add(new DiagnosticRecommendation
            {
                Priority = "Recomendado",
                Category = "Refrigeração",
                Title = $"Temperatura elevada em operação ({maxCpu:F0}°C)",
                Detail = "A margem térmica está reduzida.",
                SuggestedAction = "Sugerir manutenção preventiva (limpeza de cooler e renovação da pasta térmica)."
            });
        }

        // 4. Battery health (laptops)
        if (overview.Battery != null && overview.Battery.WearLevelPercent >= 35)
        {
            recs.Add(new DiagnosticRecommendation
            {
                Priority = overview.Battery.WearLevelPercent >= 60 ? "Crítico" : "Recomendado",
                Category = "Bateria",
                Title = $"Bateria com desgaste de {overview.Battery.WearLevelPercent:F0}%",
                Detail = $"Capacidade útil caiu para {overview.Battery.FullChargeCapacityMwh:F0} mWh (original: {overview.Battery.DesignCapacityMwh:F0} mWh).",
                SuggestedAction = "Recomendar substituição da bateria para restaurar a autonomia do notebook."
            });
        }

        // 5. RAM stress errors
        if (stressResults != null && stressResults.Any(r => r.ErrorsDetected > 0))
        {
            recs.Add(new DiagnosticRecommendation
            {
                Priority = "Crítico",
                Category = "Memória RAM",
                Title = "Erros de memória detectados no teste de estresse!",
                Detail = "Foram detectados erros de integridade de bits na RAM, causa direta de Telas Azuis (BSOD) e corrupção de arquivos.",
                SuggestedAction = "Limpar contatos dos módulos ou testar cada pente individualmente para substituir o módulo defeituoso."
            });
        }

        // 6. Drivers, Updates & BSODs
        if (driverErrors > 0)
        {
            recs.Add(new DiagnosticRecommendation
            {
                Priority = "Recomendado",
                Category = "Drivers",
                Title = $"{driverErrors} dispositivo(s) com erro ou sem driver",
                Detail = "Drivers ausentes ou corrompidos reduzem estabilidade, vídeo, áudio e rede.",
                SuggestedAction = "Atualizar drivers via módulo Drivers (Windows Update WHQL / SDIO)."
            });
        }

        if (bsodCount > 0)
        {
            recs.Add(new DiagnosticRecommendation
            {
                Priority = "Recomendado",
                Category = "Sistema",
                Title = $"{bsodCount} registro(s) de Tela Azul (Minidump) encontrados",
                Detail = "O equipamento apresentou travamentos graves recentemente.",
                SuggestedAction = "Executar DISM + SFC, atualizar drivers de vídeo/chipset e validar estabilidade com teste de RAM e SSD."
            });
        }

        if (pendingUpdates > 0)
        {
            recs.Add(new DiagnosticRecommendation
            {
                Priority = "Otimização",
                Category = "Sistema",
                Title = $"{pendingUpdates} atualização(ões) pendentes do Windows",
                Detail = "Manter o Windows atualizado corrige vulnerabilidades de segurança e bugs de estabilidade.",
                SuggestedAction = "Aplicar atualizações na aba Central de Updates."
            });
        }

        if (recs.Count == 0)
        {
            recs.Add(new DiagnosticRecommendation
            {
                Priority = "Otimização",
                Category = "Geral",
                Title = "Equipamento em ótimo estado geral",
                Detail = "Todos os indicadores analisados estão dentro dos parâmetros saudáveis.",
                SuggestedAction = "Equipamento pronto para entrega ao cliente com laudo técnico."
            });
        }

        return recs;
    }
}
