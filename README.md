# Fenner Control

Software completo, independente e pessoal para o mouse **PCYES Fenner 8K** (PMGFBV8K), feito para substituir o
programa original com uma interface moderna. Uso pessoal, sem vínculo com a PCYES.

## O que ele faz

- **Bateria em tempo real**, inclusive durante a carga, com estimativa de tempo, gráfico de 24 h,
  ícone na bandeja com a porcentagem e avisos do Windows (bateria baixa, crítica e carga completa)
- **DPI**: até 6 estágios (50 a 26000, passo 50), cor do LED por estágio, estágio ativo e predefinições
- **Botões**: 5 botões, botão de DPI e roda; mouse, DPI, multimídia, navegador, atalhos prontos,
  combinação de teclas personalizada, macro ou desativado
- **Macros**: gravação pelo teclado com atrasos reais, edição de atrasos, reordenação; modos
  "repetir N vezes", "até apertar outra tecla" e "enquanto segurar"
- **Desempenho**: polling de 125 a 8000 Hz, LOD 1/2 mm, debounce, ripple control, angle snapping e motion sync
- **Energia**: tempos de repouso leve e profundo
- **Perfis**: vários perfis, exportar e importar
- Só envia ao mouse o que mudou; tudo fica registrado em `%APPDATA%\FennerControl\fenner.log`

## Como instalar

O executável pronto fica em `dist/FennerControl.exe`. É um arquivo único (ícone e tema embutidos)
e roda em qualquer Windows 10/11 sem instalar nada além do que já vem no sistema (.NET Framework 4.8).

- **Usar direto:** abra `dist/FennerControl.exe`.
- **Instalar:** dê dois cliques em `instalar.cmd`. Ele copia o app para
  `%LOCALAPPDATA%\Programs\Fenner Control` e cria atalhos no Menu Iniciar e na Área de Trabalho.
  `desinstalar.cmd` remove (os perfis continuam em `%APPDATA%\FennerControl`).
- **Compilar de novo:** `build.cmd` gera um novo `dist/FennerControl.exe` a partir de `src/`.

Não depende do software original da PCYES: pode desinstalá-lo.

## Protocolo (receptor 8K, VID `1D57` PID `205C`)

Leitura: coleção HID Usage Page `0x000A` (relatórios de 5 bytes) envia `03 8C <tipo> <a> <b>` —
`40` bateria (`a` = estado: 3 carregando, 2 completo; `b` = %), `10` estágio de DPI, `20` polling.

Escrita: relatórios *feature* na coleção Usage Page `0x000B`. Checksum = soma de 16 bits (big-endian)
dos bytes a partir do índice 3.

| Cmd | Bytes | Conteúdo |
|-----|-------|----------|
| `04` | 56 | LOD, ripple, máscara de estágios, angle snap, motion sync, 8 DPIs (`DPI/50-1`, LSB e MSB), estágio atual, cores RGB |
| `05` | 15 | modo/brilho/velocidade do LED, repouso profundo (min), repouso leve (×0,5 min), debounce (×2 ms) |
| `06` | 9 | `((polling+1)<<4) \| (normal+1)` e complemento |
| `08` | 59 | 18 slots × (código, modificador, tecla) |
| `09` | 111 | macro (enviada em 2 relatórios de 64 bytes `09 40 página parte`), páginas 1/5/9/13/17 |
| `0C` | 10 | restaurar padrão de fábrica |

`tools/FennerProbe.ps1` é o script de diagnóstico que registra os relatórios recebidos.
