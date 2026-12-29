using System.Net;
using System.Text;
using System.Text.Json;
using NyshimuraDiag.Core.Models;

namespace NyshimuraDiag.Core.Services;

public sealed class HardwareDiffItem
{
    public string Component { get; init; } = "";
    public string BeforeValue { get; init; } = "";
    public string AfterValue { get; init; } = "";
    public bool Changed { get; init; }
    public string StatusLabel => Changed ? "⚠ Alterado" : "✔ OK";
}

public sealed class ReportExportService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public void SaveSnapshot(BenchSnapshot snapshot, string filePath)
    {
        var json = JsonSerializer.Serialize(snapshot, JsonOpts);
        File.WriteAllText(filePath, json, Encoding.UTF8);
    }

    public BenchSnapshot? LoadSnapshot(string filePath)
    {
        if (!File.Exists(filePath)) return null;
        return JsonSerializer.Deserialize<BenchSnapshot>(File.ReadAllText(filePath, Encoding.UTF8));
    }

    public List<HardwareDiffItem> CompareHardwareIntegrity(BenchSnapshot before, BenchSnapshot after)
    {
        var diffs = new List<HardwareDiffItem>();
        var b = before.System;
        var a = after.System;

        void Add(string comp, string bv, string av) =>
            diffs.Add(new HardwareDiffItem
            {
                Component = comp,
                BeforeValue = bv,
                AfterValue = av,
                Changed = !string.Equals(bv.Trim(), av.Trim(), StringComparison.OrdinalIgnoreCase)
            });

        Add("Processador (CPU)", b.CpuName, a.CpuName);
        Add("Placa-Mãe & Serial", $"{b.MotherboardManufacturer} {b.MotherboardModel} (S/N: {b.MotherboardSerial})",
            $"{a.MotherboardManufacturer} {a.MotherboardModel} (S/N: {a.MotherboardSerial})");
        Add("Placa de Vídeo (GPU)",
            string.Join(" + ", b.Gpus.Select(g => g.Name)),
            string.Join(" + ", a.Gpus.Select(g => g.Name)));
        Add("Memória RAM Total & Pentes",
            $"{b.TotalRamGb:F1} GB ({b.RamModules.Count} pente(s): {string.Join(", ", b.RamModules.Select(m => $"{m.CapacityGb:F0}GB {m.Manufacturer} S/N:{m.SerialNumber}"))})",
            $"{a.TotalRamGb:F1} GB ({a.RamModules.Count} pente(s): {string.Join(", ", a.RamModules.Select(m => $"{m.CapacityGb:F0}GB {m.Manufacturer} S/N:{m.SerialNumber}"))})");
        Add("Discos (SSD/NVMe/HDD & Seriais)",
            string.Join(" | ", b.StorageDrives.Select(d => $"{d.Model} ({d.SizeGb:F0}GB, S/N:{d.SerialNumber})")),
            string.Join(" | ", a.StorageDrives.Select(d => $"{d.Model} ({d.SizeGb:F0}GB, S/N:{d.SerialNumber})")));
        if (b.Battery != null || a.Battery != null)
        {
            Add("Bateria (Capacidade Original)",
                b.Battery != null ? $"{b.Battery.DesignCapacityMwh:F0} mWh (Saúde {b.Battery.HealthPercent:F0}%)" : "Sem bateria",
                a.Battery != null ? $"{a.Battery.DesignCapacityMwh:F0} mWh (Saúde {a.Battery.HealthPercent:F0}%)" : "Sem bateria");
        }
        return diffs;
    }

    public string ExportHtmlReport(BenchSnapshot current, BenchSnapshot? beforeSnapshot, string outputPath)
    {
        var sb = new StringBuilder();
        var sys = current.System;
        string E(string? s) => WebUtility.HtmlEncode(s ?? "");

        sb.AppendLine("<!DOCTYPE html><html lang='pt-BR'><head><meta charset='utf-8'/>");
        sb.AppendLine($"<title>Laudo de Conferência do PC — Nyshimura Diag — {E(sys.MachineName)}</title>");
        sb.AppendLine(@"<style>
            body { font-family: 'Segoe UI', system-ui, sans-serif; margin: 0; padding: 28px; background: #f8fafc; color: #0f172a; }
            .sheet { max-width: 980px; margin: 0 auto; background: #fff; border-radius: 16px; box-shadow: 0 10px 30px rgba(15,23,42,.08); padding: 34px; }
            .header { display: flex; justify-content: space-between; align-items: center; border-bottom: 2px solid #e2e8f0; padding-bottom: 18px; margin-bottom: 22px; }
            .brand { display: flex; align-items: center; gap: 14px; }
            .logo { width: 48px; height: 48px; border-radius: 12px; background: linear-gradient(135deg,#0f172a,#1e3a8a); color: #38bdf8; font-weight: 900; font-size: 26px; display: flex; align-items: center; justify-content: center; }
            h1 { margin: 0; font-size: 21px; }
            .sub { color: #64748b; font-size: 13px; }
            .badge { display: inline-block; padding: 5px 12px; border-radius: 999px; font-weight: 700; font-size: 12px; }
            .badge-antes { background: #fef3c7; color: #92400e; }
            .badge-depois { background: #dcfce7; color: #166534; }
            .audit-ok { background: #f0fdf4; border: 1px solid #86efac; color: #166534; padding: 14px 16px; border-radius: 12px; margin-bottom: 16px; font-weight: 600; }
            .audit-warn { background: #fef2f2; border: 1px solid #fca5a5; color: #991b1b; padding: 14px 16px; border-radius: 12px; margin-bottom: 16px; font-weight: 600; }
            .grid { display: grid; grid-template-columns: repeat(2, 1fr); gap: 14px; margin-bottom: 20px; }
            .card { border: 1px solid #e2e8f0; border-radius: 12px; padding: 14px 16px; background: #f8fafc; }
            .card h3 { margin: 0 0 6px 0; font-size: 11.5px; text-transform: uppercase; letter-spacing: .05em; color: #64748b; }
            .card .val { font-size: 14.5px; font-weight: 600; }
            h2 { font-size: 16.5px; margin: 24px 0 10px; border-left: 4px solid #2563eb; padding-left: 10px; }
            table { width: 100%; border-collapse: collapse; margin-bottom: 16px; font-size: 12.5px; }
            th, td { text-align: left; padding: 9px 10px; border-bottom: 1px solid #e2e8f0; vertical-align: top; }
            th { background: #f1f5f9; color: #334155; font-weight: 600; }
            tr.changed { background: #fef2f2; }
            .rec { border-radius: 10px; padding: 12px 14px; margin-bottom: 10px; border-left: 4px solid #2563eb; background: #f8fafc; }
            .rec.crit { border-left-color: #dc2626; background: #fef2f2; }
            .rec.warn { border-left-color: #d97706; background: #fffbeb; }
            .rec.ok { border-left-color: #16a34a; background: #f0fdf4; }
            .footer { margin-top: 28px; padding-top: 14px; border-top: 1px solid #e2e8f0; font-size: 12px; color: #64748b; display: flex; justify-content: space-between; }
            @media print { body { background: #fff; padding: 0; } .sheet { box-shadow: none; padding: 12px; } }
        </style></head><body><div class='sheet'>");

        sb.AppendLine("<div class='header'>");
        sb.AppendLine("<div class='brand'><div class='logo'>N</div><div><h1>Nyshimura Diag — Laudo Pessoal de Conferência &amp; Saúde do PC</h1>");
        sb.AppendLine($"<div class='sub'>Proprietário: {E(string.IsNullOrWhiteSpace(current.CustomerName) ? sys.UserName : current.CustomerName)} | Equipamento: {E(sys.MachineName)} | Referência: {E(string.IsNullOrWhiteSpace(current.ServiceOrder) ? "Conferência Pessoal" : current.ServiceOrder)}</div></div></div>");
        var stageClass = current.Stage == "DEPOIS" ? "badge-depois" : "badge-antes";
        sb.AppendLine($"<div style='text-align:right'><span class='badge {stageClass}'>LAUDO: {E(current.Stage)}</span><div class='sub' style='margin-top:6px'>{current.CapturedAt:dd/MM/yyyy HH:mm}</div></div></div>");

        // Anti-Tamper Before vs After Hardware Integrity Check
        if (beforeSnapshot != null)
        {
            var diffs = CompareHardwareIntegrity(beforeSnapshot, current);
            int changedCount = diffs.Count(d => d.Changed);

            sb.AppendLine("<h2>1. Conferência Anti-Troca de Peças (ANTES × DEPOIS)</h2>");
            if (changedCount == 0)
                sb.AppendLine("<div class='audit-ok'>✅ CONFERÊNCIA APROVADA: Todas as peças principais e números de série permanecem idênticos ao registro ANTES!</div>");
            else
                sb.AppendLine($"<div class='audit-warn'>⚠️ ATENÇÃO: {changedCount} componente(s) apresentaram alteração em relação ao registro ANTES! Confira abaixo se a troca foi autorizada por você.</div>");

            sb.AppendLine("<table><thead><tr><th>Componente</th><th>Como estava (ANTES)</th><th>Como está agora (DEPOIS)</th><th>Status</th></tr></thead><tbody>");
            foreach (var d in diffs)
            {
                sb.AppendLine($"<tr class='{(d.Changed ? "changed" : "")}'><td><strong>{E(d.Component)}</strong></td><td>{E(d.BeforeValue)}</td><td>{E(d.AfterValue)}</td><td><strong>{(d.Changed ? "⚠️ ALTERADO" : "✅ IGUAL")}</strong></td></tr>");
            }
            sb.AppendLine($"<tr><td><strong>Índice de Saúde Geral</strong></td><td>{beforeSnapshot.System.HealthScore}/100</td><td>{sys.HealthScore}/100</td><td>{(sys.HealthScore >= beforeSnapshot.System.HealthScore ? "✅ OK/Melhorou" : "⚠️ Caiu")}</td></tr>");
            sb.AppendLine($"<tr><td><strong>Temperatura CPU / GPU</strong></td><td>{beforeSnapshot.CpuTempC?.ToString("F1") ?? "N/D"}°C / {beforeSnapshot.GpuTempC?.ToString("F1") ?? "N/D"}°C</td><td>{current.CpuTempC?.ToString("F1") ?? "N/D"}°C / {current.GpuTempC?.ToString("F1") ?? "N/D"}°C</td><td>Comparativo</td></tr>");
            sb.AppendLine("</tbody></table>");
        }

        // Complete Hardware Inventory with Serial Numbers
        sb.AppendLine("<h2>2. Inventário Completo de Peças (com Números de Série)</h2><div class='grid'>");
        sb.AppendLine($"<div class='card'><h3>Processador ({E(sys.CpuBrand.BrandName)})</h3><div class='val'>{E(sys.CpuName)}</div><div class='sub'>{sys.CpuCores} núcleos / {sys.CpuThreads} threads</div></div>");
        sb.AppendLine($"<div class='card'><h3>Placa-Mãe &amp; BIOS</h3><div class='val'>{E(sys.MotherboardManufacturer)} {E(sys.MotherboardModel)}</div><div class='sub'>Serial: <strong>{E(string.IsNullOrWhiteSpace(sys.MotherboardSerial) ? "N/D" : sys.MotherboardSerial)}</strong> | BIOS {E(sys.BiosVersion)}</div></div>");
        sb.AppendLine($"<div class='card'><h3>Placa(s) de Vídeo (GPU)</h3><div class='val'>{E(string.Join(" + ", sys.Gpus.Select(g => g.Name)))}</div><div class='sub'>Driver: {E(sys.Gpus.FirstOrDefault()?.DriverVersion)}</div></div>");
        sb.AppendLine($"<div class='card'><h3>Sistema Operacional</h3><div class='val'>{E(sys.OsName)}</div><div class='sub'>{E(sys.OsArchitecture)} | Saúde Geral: {sys.HealthScore}/100</div></div>");
        sb.AppendLine("</div>");

        // RAM Sticks Table (with Serial Numbers!)
        sb.AppendLine("<h2>3. Pentes de Memória RAM Instalados</h2><table><thead><tr><th>Slot</th><th>Capacidade</th><th>Tipo / Vel.</th><th>Fabricante</th><th>Part Number</th><th>Nº de Série</th></tr></thead><tbody>");
        foreach (var r in sys.RamModules)
            sb.AppendLine($"<tr><td>{E(r.BankLabel)}</td><td><strong>{r.CapacityGb:F0} GB</strong></td><td>{E(r.MemoryType)} {r.SpeedMhz} MHz</td><td>{E(r.Manufacturer)}</td><td>{E(r.PartNumber)}</td><td><code>{E(string.IsNullOrWhiteSpace(r.SerialNumber) ? "N/D" : r.SerialNumber)}</code></td></tr>");
        sb.AppendLine("</tbody></table>");

        // Storage Drives Table (with Serial Numbers!)
        sb.AppendLine("<h2>4. Discos / SSDs / HDs Instalados</h2><table><thead><tr><th>Modelo</th><th>Tipo</th><th>Tamanho</th><th>Nº de Série</th><th>Saúde</th><th>Temp.</th></tr></thead><tbody>");
        foreach (var d in sys.StorageDrives)
            sb.AppendLine($"<tr><td><strong>{E(d.Model)}</strong></td><td>{E(d.MediaType)}</td><td>{d.SizeGb:F0} GB</td><td><code>{E(string.IsNullOrWhiteSpace(d.SerialNumber) ? "N/D" : d.SerialNumber)}</code></td><td>{d.HealthPercent}% ({E(d.Status)})</td><td>{(d.TemperatureC.HasValue ? $"{d.TemperatureC:F0}°C" : "--")}</td></tr>");
        sb.AppendLine("</tbody></table>");

        // Peripherals & Network Adapters (Complete Audit)
        sb.AppendLine("<h2>5. Periféricos &amp; Adaptadores Conectados</h2><table><thead><tr><th>Categoria</th><th>Dispositivo / Modelo</th><th>Fabricante / Detalhe</th></tr></thead><tbody>");
        foreach (var p in sys.Peripherals)
            sb.AppendLine($"<tr><td>{E(p.Category)}</td><td>{E(p.Name)}</td><td>{E(p.Manufacturer)}</td></tr>");
        foreach (var n in sys.NetworkAdapters)
            sb.AppendLine($"<tr><td>Rede ({(n.IsUp ? "Ativa" : "Inativa")})</td><td>{E(n.Name)}</td><td>MAC: <code>{E(n.MacAddress)}</code></td></tr>");
        sb.AppendLine("</tbody></table>");

        if (sys.Battery != null)
            sb.AppendLine($"<div class='card'><h3>Bateria do Notebook</h3><div class='val'>Saúde: {sys.Battery.HealthPercent:F0}% (Desgaste: {sys.Battery.WearLevelPercent:F0}%)</div><div class='sub'>Capacidade Atual: {sys.Battery.FullChargeCapacityMwh:F0} mWh | Capacidade Original de Fábrica: {sys.Battery.DesignCapacityMwh:F0} mWh</div></div>");

        // Smart Recommendations in plain user language
        sb.AppendLine("<h2>6. O que Você Pode Melhorar no Seu PC (Análise Automática)</h2>");
        foreach (var rec in current.Recommendations)
        {
            var cls = rec.Priority == "Crítico" ? "crit" : rec.Priority == "Recomendado" ? "warn" : "ok";
            sb.AppendLine($"<div class='rec {cls}'><strong>[{E(rec.Priority.ToUpperInvariant())}] {E(rec.Category)} — {E(rec.Title)}</strong><div style='margin-top:4px;font-size:13px'>{E(rec.Detail)}</div><div style='margin-top:4px;font-size:13px'><em>O que fazer: {E(rec.SuggestedAction)}</em></div></div>");
        }

        if (!string.IsNullOrWhiteSpace(current.Notes))
            sb.AppendLine($"<h2>7. Suas Anotações</h2><div class='card'>{E(current.Notes).Replace("\n", "<br/>")}</div>");

        sb.AppendLine("<div class='footer'><span>Gerado por <strong>Nyshimura Diag</strong> (https://nyshimura.pe.hu)</span><span>Guarde este arquivo e o .json ANTES de levar seu PC à assistência (Ctrl+P para salvar PDF)</span></div>");
        sb.AppendLine("</div></body></html>");

        File.WriteAllText(outputPath, sb.ToString(), Encoding.UTF8);
        return outputPath;
    }
}
