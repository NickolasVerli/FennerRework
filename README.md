# Fenner Control

Painel de bateria para o mouse **PCYES Fenner 8K** (PMGFBV8K), feito para uso pessoal.

- Porcentagem da bateria em tempo real, inclusive durante a carga
- Estimativa de tempo até 100% / autonomia restante
- Avisos do Windows: bateria baixa (10/15/20/30%), crítica e carga completa
- Ícone na bandeja com a porcentagem, gráfico das últimas 24h
- Opção de iniciar com o Windows

## Como instalar em outro PC

1. Baixe o repositório (Code → Download ZIP) e extraia.
2. Dê dois cliques em `build.cmd`. Ele compila com o compilador C# que já vem no Windows
   (.NET Framework 4) e abre o `FennerControl.exe`. Não precisa instalar nada.
3. No painel, ligue **Iniciar com o Windows** se quiser.

Configurações e histórico ficam em `%APPDATA%\FennerControl`.

## Como funciona

O receptor 8K (VID `1D57`, PID `205C`) expõe uma coleção HID com Usage Page `0x000A`
(relatórios de entrada de 5 bytes). A cada ~2 s ele envia:

```
03 8C 40 <estado> <porcentagem>
```

`estado`: `3` = carregando, `2` = completo, outro valor = na bateria. O app só **lê** esses
relatórios; não envia comandos ao mouse. Botões, DPI e macros continuam no software original
(`C:\Program Files (x86)\Fenner\Mouse.exe`).

`tools/FennerProbe.ps1` é o script de diagnóstico usado para confirmar o protocolo
(lista as interfaces HID do mouse e registra os relatórios recebidos).
