<div align="center">

# doka · otimizador de PC

Limpeza, tweaks e Modo Jogo para Windows num app de menos de 300 KB. Ele mostra o que vai mudar antes e deixa desfazer.

Cleanup, tweaks and Game Mode for Windows in an app under 300 KB. It shows what it will change first and lets you undo it.

[![Baixar / Download](https://img.shields.io/github/v/release/Dokaxz/doka-otimizador-pc?label=baixar%20%2F%20download&style=for-the-badge&color=3aa0ff&labelColor=111)](https://github.com/Dokaxz/doka-otimizador-pc/releases/latest)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-111?style=for-the-badge&logo=windows)
![.NET Framework 4.8](https://img.shields.io/badge/.NET%20Framework-4.8-111?style=for-the-badge)
![Licença MIT](https://img.shields.io/badge/licen%C3%A7a-MIT-111?style=for-the-badge)

<img src="docs/inicio.png" alt="Tela inicial do Doka com uso de processador, placa de vídeo, memória, internet e disco" width="800">

[Português](#português) · [English](#english)

</div>

## Português

### O que ele faz

| Aba | O que tem |
|---|---|
| Início | Uso de CPU, memória, placa de vídeo, disco e ping, mais os atalhos mais usados |
| Limpeza | Caches, logs e temporários do Windows, navegadores, Discord, Epic/Unreal, Unity, Riot, Battle.net, EA, Ubisoft, GOG, Rockstar, Minecraft, Roblox e FiveM. Primeiro ele mostra quanto vai liberar e só depois apaga. Saves, configurações e jogos instalados ficam intactos. |
| Tweaks | Modo de Jogo do Windows, desligar Game DVR e Xbox Game Bar, prioridade de CPU/GPU para jogos, mouse sem aceleração, rede de baixa latência, telemetria no mínimo, menos animações e outros. Quando você desliga um tweak, o valor original do Windows volta. |
| Desempenho | Plano de energia (até Desempenho máximo), limpeza do cache da memória e prioridade alta para os programas abertos |
| Modo Jogo | Liga sozinho quando um jogo da sua lista abre e desliga quando ele fecha |
| Inicialização | Liga e desliga o que abre junto com o Windows, igual ao Gerenciador de Tarefas |
| Disco | Mostra as maiores pastas e arquivos para você decidir o que apagar. Nessa aba o Doka não apaga nada sozinho. |
| Ferramentas | SFC, DISM e outros comandos do próprio Windows para verificar e consertar o PC |

<table>
<tr>
<td><img src="docs/limpeza.png" alt="Aba Limpeza, com quanto cada item vai liberar"></td>
<td><img src="docs/tweaks.png" alt="Aba Tweaks, com perfis prontos e cada ajuste num botão de ligar e desligar"></td>
</tr>
</table>

A interface está em português e inglês. Uma vez por dia, o Doka confere aqui nos Releases se saiu versão nova e avisa. Em Ajustes, o botão **Procurar** faz essa conferência na hora.

### Como usar

1. Baixe o **Doka.exe** em [Releases](https://github.com/Dokaxz/doka-otimizador-pc/releases/latest).
2. Dê dois cliques. Ele pede permissão de administrador, porque precisa dela para limpar e aplicar os tweaks.

Não precisa instalar nada: ele usa o .NET Framework 4.8, que já vem no Windows 10 e 11.

> Alguns antivírus acusam o Doka.exe como falso positivo. Isso é comum em programas pequenos, sem assinatura digital paga, que mexem em configurações do Windows. O código está todo aqui, e você pode ler e compilar você mesmo (veja abaixo).

### Compilar você mesmo

Não precisa de Visual Studio. O compilador C# já vem no Windows.

```powershell
powershell -ExecutionPolicy Bypass -File codigo\build.ps1
```

Isso gera o `Doka.exe` e o `Doka.zip` na pasta raiz.

### Como o código está organizado

| Pasta | O que é |
|---|---|
| `codigo/src/` | O app em C#: `Clean.cs` (limpeza), `Tweaks.cs`, `Perf.cs` (desempenho), `Pages.cs` (telas), `Native.cs` (chamadas ao Windows) |
| `codigo/ui/` | Telas em XAML (WPF) |
| `codigo/lang/en.txt` | Tradução para inglês (`português ⇒ english`) |
| `codigo/build.ps1` | Compila o exe e gera o ícone |

## English

### Features

- Cleanup of caches, logs and temp files from Windows, browsers, Discord and many games and launchers. It scans first and shows how much it will free, then deletes. Saves, settings and installed games are never touched.
- Tweaks such as Windows Game Mode, turning off Game DVR and the Xbox Game Bar, CPU/GPU priority for games, no mouse acceleration, low-latency network and minimal telemetry. Turning a tweak off restores the original Windows value.
- Performance: power plans (up to Ultimate Performance), memory cache cleanup and process priority.
- Game Mode turns on by itself when a game from your list starts and turns off when it closes.
- A startup apps manager, a viewer for your biggest folders and files, and the built-in Windows repair commands (SFC, DISM).

The interface comes in Portuguese and English. Once a day the app checks the Releases page here for a new version.

### Quick start

Download **Doka.exe** from [Releases](https://github.com/Dokaxz/doka-otimizador-pc/releases/latest) and run it. It asks for administrator rights. It needs .NET Framework 4.8, which ships with Windows 10 and 11.

Some antivirus engines flag it as a false positive. You can read the full source here and build it yourself with `codigo\build.ps1`. Visual Studio isn't needed.

## Contribuir / Contributing

Bugs, ideias e traduções são bem-vindos: abra uma [issue](https://github.com/Dokaxz/doka-otimizador-pc/issues) ou leia o [CONTRIBUTING.md](CONTRIBUTING.md).

Bugs, ideas and translations are welcome: open an [issue](https://github.com/Dokaxz/doka-otimizador-pc/issues) or see [CONTRIBUTING.md](CONTRIBUTING.md).

## Licença / License

[MIT](LICENSE). Use por sua conta e risco / Use at your own risk.
