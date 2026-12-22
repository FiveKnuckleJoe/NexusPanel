# NexusPanel

**Version 1.0.8 · Windows · TURZX / Turing Smart Screen 3.5″**

[English](#english) | [Português (Brasil)](#português-brasil)

## English

NexusPanel is a Windows desktop application for monitoring PC hardware on a compatible 3.5-inch USB serial smart display. The default landscape layout is 480 × 320 pixels, featuring a light dashboard, a clock, weather, and technology news.

### Features

- Real-time CPU usage, clock speed and temperature (where supported).
- NVIDIA GPU usage, clock speed and temperature through NVML.
- RAM usage and capacity.
- Local clock and date for João Pessoa, Brazil (UTC−03:00).
- Current weather in João Pessoa via Open-Meteo, fetched every 15 minutes.
- Portuguese technology headlines from Tecnoblog and Google News RSS, refreshed and rotated approximately every 30 minutes. Long titles wrap and paginate every 15 seconds.
- Built-in themes: Dia de sol (Sunny Day), Reator, Matrix and Circuitos.
- Portrait and landscape orientations, brightness control and live desktop preview.
- Optional static image or animated media background; actual USB playback speed depends on the display and its firmware.
- System tray controls and optional Windows sign-in startup.

### Requirements

- Windows 10 or 11 (64-bit), .NET Framework 4.8 and Windows PowerShell.
- A compatible TURZX/Turing 3.5″ revision A USB serial display (VID 1A86, PID 5722); the full-frame protocol used here is not universal.
- Internet connection for weather, news and optional sensor component downloads.
- LibreHardwareMonitor and PawnIO may be required for CPU temperature, depending on hardware. Administrator privileges may be needed for sensor access. The GPU information depends on a compatible NVIDIA driver.

This is a community project, not an official TURZX or Turing product.

### Build and run

Clone or download this repository, then open PowerShell in its root directory:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\NexusPanel.exe
```

Alternatively, double-click `Build-and-Run.cmd`. The included build script uses the Windows .NET Framework C# compiler; no Visual Studio project is required.

Connect the display with a USB data cable and close any other program using the serial port. Select **Automática (TURZX)** or the correct COM port, then connect. To enable the optional CPU temperature setup, select **Ativar temperatura da CPU** and review its prompts. To run at sign-in, select **Iniciar com o Windows**.

The application interface and news content are currently in Brazilian Portuguese. Weather and the clock are currently configured for João Pessoa; to use a different location, edit the coordinates and timezone in `src/Weather.cs` and the city label and UTC offset in `src/Renderer.cs`, then rebuild.

### Diagnostics

Run after building (diagnostics do not access the USB display unless `--usb` is added):

```powershell
Start-Process -FilePath .\NexusPanel.exe -ArgumentList '--diagnose', 'diagnostics.json' -Wait
```

Logs and preferences are stored locally in `dados/`. The optional CPU sensor components are downloaded to `sensores/`; neither folder should be committed. The display uses full-frame transfers for compatibility; smooth video playback is not guaranteed.

### Source structure

| File | Responsibility |
| --- | --- |
| `src/App.cs` | Windows Forms UI and application lifecycle |
| `src/Renderer.cs` | Dashboard, themes and headline layout |
| `src/Display.cs` | USB serial protocol and RGB565 frame transmission |
| `src/Sensors.cs` | CPU, GPU and memory readings |
| `src/CpuTemperature.cs` / `src/CpuSensorSetup.cs` | CPU temperature integration and optional setup |
| `src/Weather.cs` | Weather retrieval via Open-Meteo |
| `src/TechNews.cs` | RSS feed retrieval, filtering and headline rotation |
| `src/MediaSource.cs` | Image, GIF and video background handling |
| `src/Core.cs` | Settings, data model and logging |
| `src/Diagnostics.cs` | Diagnostic and protocol checks |

---

## Português (Brasil)

O NexusPanel é uma aplicação de desktop para Windows que exibe informações do computador em uma tela USB serial compatível de 3,5 polegadas. O tema padrão é claro, com resolução horizontal de 480 × 320 pixels, relógio, clima e notícias de tecnologia.

### Funcionalidades

- Uso, frequência e temperatura da CPU em tempo real (quando suportado).
- Uso, frequência e temperatura da GPU NVIDIA via NVML.
- Utilização e capacidade da memória RAM.
- Relógio e data de João Pessoa/PB (UTC−03:00).
- Clima de João Pessoa via Open-Meteo, consultado a cada 15 minutos.
- Notícias de tecnologia em português via RSS do Tecnoblog e Google Notícias, consultadas e alternadas aproximadamente a cada 30 minutos. Manchetes longas são ajustadas e paginadas a cada 15 segundos.
- Temas integrados: Dia de sol, Reator, Matrix e Circuitos.
- Orientações horizontal e vertical, controle de brilho e prévia ao vivo.
- Fundo de imagem estática ou mídia animada opcional; a fluidez depende da tela e do firmware.
- Ícone na bandeja do sistema e opção de iniciar com o Windows.

### Requisitos

- Windows 10 ou 11 (64 bits), .NET Framework 4.8 e Windows PowerShell.
- Tela TURZX/Turing de 3,5″ compatível com o protocolo serial da revisão A (VID 1A86, PID 5722).
- Internet para clima, notícias e downloads opcionais de sensores.
- LibreHardwareMonitor e PawnIO podem ser necessários para temperatura da CPU, dependendo do hardware. O acesso aos sensores pode exigir privilégios administrativos. As informações da GPU dependem de um driver NVIDIA compatível.

Este é um projeto independente, sem vínculo oficial com TURZX ou Turing.

### Compilação e execução

Clone ou baixe o repositório e abra o PowerShell em sua pasta:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\NexusPanel.exe
```

Também é possível executar `Build-and-Run.cmd` com dois cliques. A compilação utiliza o compilador C# do .NET Framework instalado no Windows.

Conecte a tela com um cabo USB de dados e feche outros aplicativos que utilizem a porta serial. Escolha **Automática (TURZX)** ou selecione a porta COM correta e conecte. Para preparar os componentes opcionais de temperatura, clique em **Ativar temperatura da CPU** e confira as solicitações apresentadas. Para iniciar com o sistema, marque **Iniciar com o Windows**.

A interface e o conteúdo das notícias estão em português. O clima e o relógio estão configurados para João Pessoa. Para outra cidade, altere as coordenadas e o fuso em `src/Weather.cs`, o nome da cidade e o offset UTC em `src/Renderer.cs` e recompile.

### Diagnóstico

```powershell
Start-Process -FilePath .\NexusPanel.exe -ArgumentList '--diagnose', 'diagnostics.json' -Wait
```

O diagnóstico não utiliza a tela USB, exceto quando solicitado com `--usb`. As preferências e os logs ficam em `dados/`. Os componentes opcionais de sensores são baixados em `sensores/`. Essas pastas não devem ser publicadas.

A transmissão por quadros completos prioriza a compatibilidade; vídeos e GIFs podem ter fluidez limitada na tela física.

### Estrutura

O código em `src/` separa a interface Windows Forms, renderização, comunicação USB, sensores, clima, notícias e diagnóstico. Consulte a tabela na seção em inglês.

## External components / Componentes externos

- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) — optional CPU sensor library / biblioteca opcional de sensores.
- [PawnIO](https://github.com/namazso/PawnIO.Setup) — optional hardware access driver / driver opcional de acesso ao hardware.
- [Open-Meteo](https://open-meteo.com/) — weather data; review the provider's usage terms / dados meteorológicos; consulte os termos de uso do provedor.
- [Tecnoblog](https://tecnoblog.net/) and [Google News](https://news.google.com/) — RSS news; titles and publication data remain attributed to their respective sources / notícias RSS; títulos e datas permanecem atribuídos às respectivas fontes.

External components are not bundled in the repository and retain their own terms and licenses.
