namespace NyshimuraDiag.Core.Services;

public sealed class BsodGuideEntry
{
    public string Code { get; init; } = "";
    public string HexCode { get; init; } = "";
    public string Severity { get; init; } = "Alta";
    public string PlainCause { get; init; } = "";
    public string HowToFix { get; init; } = "";
}

public sealed class BsodKnowledgeService
{
    public List<BsodGuideEntry> GetAllEntries() => _entries;

    public BsodGuideEntry? MatchFromText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var upper = text.ToUpperInvariant();
        return _entries.FirstOrDefault(e =>
            upper.Contains(e.Code.ToUpperInvariant()) ||
            (!string.IsNullOrEmpty(e.HexCode) && upper.Contains(e.HexCode.ToUpperInvariant())));
    }

    public List<BsodGuideEntry> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return _entries;
        var q = query.Trim();
        return _entries.Where(e =>
            e.Code.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            e.HexCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            e.PlainCause.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            e.HowToFix.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private static readonly List<BsodGuideEntry> _entries = new()
    {
        new() {
            Code = "MEMORY_MANAGEMENT", HexCode = "0x0000001A", Severity = "Crítica",
            PlainCause = "Erro grave na memória RAM (pente defeituoso, mau contato no slot ou overclock/XMP instável).",
            HowToFix = "1) Execute o Teste de Memória RAM aqui no Nyshimura Diag. 2) Desligue o PC, retire os pentes e limpe os contatos dourados com borracha branca/álcool isopropílico. 3) Teste um pente por vez ou desative XMP/DOCP na BIOS."
        },
        new() {
            Code = "IRQL_NOT_LESS_OR_EQUAL", HexCode = "0x0000000A", Severity = "Alta",
            PlainCause = "Driver incompatível ou corrompido tentando acessar uma área proibida da memória (muito comum em drivers de rede, áudio ou vídeo).",
            HowToFix = "1) Atualize todos os drivers na aba 'Drivers & Backup'. 2) Rode SFC /scannow e DISM na aba Reparo. 3) Teste a memória RAM."
        },
        new() {
            Code = "CRITICAL_PROCESS_DIED", HexCode = "0x000000EF", Severity = "Crítica",
            PlainCause = "Um processo vital do Windows fechou inesperadamente, geralmente por arquivos corrompidos ou SSD/HDD com falha.",
            HowToFix = "1) Verifique a saúde do SSD/HDD na Visão Geral. 2) Execute DISM RestoreHealth seguido de SFC /scannow. 3) Se o disco estiver com saúde baixa, faça backup imediatamente."
        },
        new() {
            Code = "VIDEO_TDR_FAILURE", HexCode = "0x00000116", Severity = "Alta",
            PlainCause = "A placa de vídeo (NVIDIA/AMD/Intel) travou e não respondeu a tempo (nvlddmkm.sys / amdkmdag.sys) — pode ser driver ou superaquecimento.",
            HowToFix = "1) Monitore a temperatura da GPU na aba Sensores. 2) Reinstale o driver de vídeo de forma limpa (usando DDU + driver oficial). 3) Verifique a fonte de alimentação e limpeza da GPU."
        },
        new() {
            Code = "DPC_WATCHDOG_VIOLATION", HexCode = "0x00000133", Severity = "Alta",
            PlainCause = "Um driver (frequentemente de SSD/NVMe, Wi-Fi ou placa de vídeo) travou o processador por tempo demais.",
            HowToFix = "1) Atualize o driver de armazenamento (SATA/NVMe) e Wi-Fi/Rede. 2) Atualize o firmware do SSD no site do fabricante. 3) Rode o Windows Update."
        },
        new() {
            Code = "WHEA_UNCORRECTABLE_ERROR", HexCode = "0x00000124", Severity = "Crítica",
            PlainCause = "Erro fatal de HARDWARE detectado pelo próprio processador (superaquecimento, voltagem baixa, overclock instável ou CPU/placa-mãe com defeito).",
            HowToFix = "1) Cheque a temperatura da CPU imediatamente! 2) Restaure a BIOS para os padrões de fábrica (Load Optimized Defaults). 3) Troque a pasta térmica e teste a estabilidade."
        },
        new() {
            Code = "PAGE_FAULT_IN_NONPAGED_AREA", HexCode = "0x00000050", Severity = "Alta",
            PlainCause = "O Windows procurou um dado na memória RAM que não estava lá — causado por RAM defeituosa, driver bugado ou setor ruim no SSD.",
            HowToFix = "1) Rode o Teste de Memória RAM. 2) Verifique a saúde do SSD e rode chkdsk / SFC. 3) Desinstale antivírus de terceiros conflitantes."
        },
        new() {
            Code = "KERNEL_POWER (Event ID 41)", HexCode = "Event 41", Severity = "Alta",
            PlainCause = "O computador desligou ou reiniciou de forma abrupta sem encerrar o Windows corretamente (queda de energia, fonte fraca, superaquecimento ou travamento total).",
            HowToFix = "1) Monitore temperaturas em estresse (se passar de 95°C, o PC desliga por proteção). 2) Teste a fonte de alimentação/carregador. 3) Desative Inicialização Rápida do Windows."
        },
        new() {
            Code = "INACCESSIBLE_BOOT_DEVICE", HexCode = "0x0000007B", Severity = "Crítica",
            PlainCause = "O Windows perdeu acesso ao disco de inicialização (modo AHCI/RAID/VMD alterado na BIOS ou SSD com defeito).",
            HowToFix = "1) Entre na BIOS e verifique se o modo SATA/VMD/AHCI não foi alterado. 2) Verifique cabos SATA/encaixe M.2. 3) Verifique a saúde do SSD."
        },
        new() {
            Code = "SYSTEM_SERVICE_EXCEPTION", HexCode = "0x0000003B", Severity = "Média",
            PlainCause = "Falha em um driver de sistema (frequentemente vídeo, áudio ou software de overlay/antivirus).",
            HowToFix = "1) Atualize drivers de vídeo e chipset. 2) Execute SFC /scannow + DISM. 3) Atualize o Windows."
        },
        new() {
            Code = "CLOCK_WATCHDOG_TIMEOUT", HexCode = "0x00000101", Severity = "Crítica",
            PlainCause = "Um dos núcleos do processador parou de responder — clássico de overclock instável, BIOS desatualizada ou superaquecimento.",
            HowToFix = "1) Remova qualquer overclock/undervolt na BIOS. 2) Atualize a BIOS da placa-mãe. 3) Verifique refrigeração e temperatura da CPU."
        },
        new() {
            Code = "DRIVER_POWER_STATE_FAILURE", HexCode = "0x0000009F", Severity = "Média",
            PlainCause = "Um driver não conseguiu entrar ou sair corretamente do modo de suspensão/hibernação (comum em notebooks com GPU dedicada).",
            HowToFix = "1) Atualize drivers de vídeo, chipset e energia do fabricante do notebook. 2) Altere o plano de energia para Alto Desempenho ou Equilibrado."
        },
        new() {
            Code = "UNEXPECTED_STORE_EXCEPTION", HexCode = "0x00000154", Severity = "Alta",
            PlainCause = "Falha ao ler/gravar dados no armazenamento (SSD/HDD com bad blocks ou cabo SATA frouxo).",
            HowToFix = "1) Verifique a saúde S.M.A.R.T. do disco imediatamente. 2) Troque o cabo SATA ou teste o SSD em outro slot. 3) Rode SFC e DISM."
        },
        new() {
            Code = "KERNEL_SECURITY_CHECK_FAILURE", HexCode = "0x00000139", Severity = "Alta",
            PlainCause = "Corrupção de estrutura interna do Windows causada por driver antigo, memória RAM instável ou arquivo de sistema corrompido.",
            HowToFix = "1) Atualize todos os drivers. 2) Execute Teste de Memória RAM. 3) Rode DISM + SFC /scannow."
        },
        new() {
            Code = "KMODE_EXCEPTION_NOT_HANDLED", HexCode = "0x0000001E", Severity = "Alta",
            PlainCause = "Um programa ou driver em modo kernel gerou um erro não tratado.",
            HowToFix = "1) Desative a Inicialização Rápida do Windows. 2) Atualize drivers de rede e vídeo. 3) Teste a memória RAM."
        },
        new() {
            Code = "BAD_POOL_HEADER / BAD_POOL_CALLER", HexCode = "0x00000019", Severity = "Média",
            PlainCause = "Erro de alocação de memória por um driver de periférico ou antivírus.",
            HowToFix = "1) Desconecte periféricos USB não essenciais para testar. 2) Atualize drivers. 3) Execute o Teste de RAM."
        },
        new() {
            Code = "NTFS_FILE_SYSTEM", HexCode = "0x00000024", Severity = "Alta",
            PlainCause = "Corrupção no sistema de arquivos NTFS do disco.",
            HowToFix = "1) Abra o Prompt como Admin e agende 'chkdsk C: /f /r'. 2) Verifique a saúde do SSD/HDD."
        },
        new() {
            Code = "WHEA-Logger (Erro de Hardware)", HexCode = "WHEA", Severity = "Crítica",
            PlainCause = "Alerta de erro corrigido ou fatal em CPU, memória RAM ou barramento PCIe (GPU/NVMe).",
            HowToFix = "1) Verifique temperaturas. 2) Reencaixe placa de vídeo, SSD NVMe e memórias. 3) Atualize a BIOS."
        }
    };
}
