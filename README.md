# Nyshimura Diag — Suíte Técnica de Bancada Windows

**Nyshimura Diag** é uma suíte all-in-one nativa (C# / .NET 8 + WPF-UI) para diagnóstico, monitoramento de sensores, testes de estresse, drivers, atualizações, loja de instalação em massa via WinGet, ferramentas de recuperação e geração de laudos técnicos **ANTES × DEPOIS** com consultor inteligente de melhorias e troca de peças.

## Principais Recursos
- **Tema Automático (Claro / Escuro):** Acompanha em tempo real o tema e a cor de destaque do Windows de qualquer PC ou notebook.
- **Identificação Visual de Hardware:** Badges e logos por marca (Intel Core/Ultra/Xeon, AMD Ryzen/Threadripper, NVIDIA GeForce RTX, AMD Radeon, Samsung, Kingston, WD, Seagate, Crucial, ASUS, MSI, Gigabyte, Dell, Lenovo, HP, Acer, etc.).
- **Sensores & Temperaturas ao Vivo:** Powered by `LibreHardwareMonitorLib` + gráficos em tempo real (`ScottPlot 5`).
- **Testes de Estresse com Proteção Térmica:** CPU Multi-thread, Memória RAM (bit-flip), GPU 3D Burn-In e Benchmark de Disco (Sequencial + 4K IOPS).
- **Bancada & Periféricos:** Teste de Tela (Dead Pixel), Matriz de Teclado, Áudio Estéreo (L/R), Relatório de Bateria, Ping/Jitter de Rede, S.M.A.R.T. e Análise de BSOD (Minidumps + Event Log).
- **Drivers & Backup:** Inventário completo WMI, detecção de dispositivos com erro, busca e instalação de drivers WHQL via Microsoft Update Catalog, Ponto de Restauração e Backup Completo (`pnputil /export-driver`).
- **Updates & Loja WinGet:** Windows Update integrado, atualização de programas (`winget upgrade`), loja visual com catálogo curado + busca online + instalação em massa silenciosa + exportador de script `.BAT`.
- **Reparo, Chaves & Laudo Antes/Depois:** `SFC`, `DISM`, limpeza, atalhos Hiren's/WinPE, Chave OEM do Windows, senhas de Wi-Fi salvas, gestão de contas locais, Consultor Inteligente de peças/upgrades e Laudo Técnico comparativo em HTML/PDF.

## Como Executar / Compilar
```powershell
# Compilar solução
dotnet build NyshimuraDiag.sln -c Release

# Gerar versão portátil Self-Contained para Pendrive de Bancada
dotnet publish src\NyshimuraDiag.App\NyshimuraDiag.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o .\publish\NyshimuraDiag_Portable
```
> **Nota:** Execute sempre como **Administrador** para habilitar a leitura de sensores de hardware, S.M.A.R.T., drivers e ferramentas de reparo.
