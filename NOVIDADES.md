## Novidades da v0.18 (Melhora Aí)

**MELHORA JOGOS**
- **Sessão de jogo:** grave de 1 a 10 minutos enquanto joga e veja FPS médio, 1% low, 0,1% low e engasgos por minuto, com o
  gráfico do tempo de cada quadro, o que segurou o FPS (placa de vídeo, processador, memória, temperatura ou limite de FPS),
  o passo a passo do que fazer e os ajustes do Windows e da BIOS para este PC. Compara com a sessão anterior do mesmo jogo.
- **Modo jogo automático:** o perfil do jogo (prioridade e plano Alto desempenho) é aplicado quando ele abre por qualquer
  caminho (Steam, atalho ou o app) e desfeito quando fecha.

**MELHORA OTIMIZA**
- **O que está pesando agora:** mede todos os programas por 3 s (processador, disco e memória), explica cada um em
  português e oferece fechar ou tirar da inicialização do Windows.

**Quedas e reinícios**
- **Reparar o Windows:** roda o DISM e o SFC do próprio Windows com barra de progresso e explica o resultado em
  português; sugere quando houve tela azul e oferece reiniciar se algo foi consertado.

**MELHORA DRIVER**
- **Driver de chipset:** nos Ryzen, compara o AMD Chipset Software instalado com o do site da AMD e baixa o novo
  (assinatura da AMD conferida, ponto de restauração). Na Intel, explica e abre o assistente oficial.

**Rede**
- **Windows Update enviando para outros PCs:** mostra se a Otimização de Entrega usa o upload da sua internet para mandar
  atualizações a outros PCs (e quanto enviou no mês) e troca para "só rede local" com um clique, com DESFAZER.

**Ryzen X3D de dois CCDs (7900X3D, 7950X3D, 9900X3D, 9950X3D)**
- **Checkup:** confere o que a AMD pede para o jogo rodar nos núcleos com o 3D V-Cache: plano Equilibrado, driver
  "AMD 3D V-Cache Performance Optimizer" (chipset) e Xbox Game Bar, com botão para cada um.
- **Corrigido:** nesses processadores o app não ativa mais o Alto desempenho (Checkup, Otimização, perfil do jogo e
  Modo jogo automático), porque ele impede o driver da AMD de mandar o jogo para os núcleos certos.

**Jogos no HD**
- **Checkup:** avisa quando um jogo (Steam, Epic, GOG ou Ubisoft) está instalado no HD e o PC tem SSD, com o espaço livre
  no SSD e como mover em cada loja. Só avisa: não move nada.

**Atualizadores em segundo plano**
- **Inicialização:** atualizadores de outros programas (Google Chrome, Brave, Dropbox, Adobe Acrobat) que iniciam com o
  Windows podem passar para Manual; o programa continua se atualizando pela tarefa agendada dele. Lista fechada: antivírus,
  VPN, backup, acesso remoto, drivers e serviços do Windows nunca aparecem. Cada troca tem DESFAZER.

**Apps pré-instalados**
- **Remover o que vem com o Windows e ninguém usa** (Instalar apps): Notícias, Clima, Solitaire, Clipchamp, Vincular ao Celular e
  outros de uma lista fechada. Xbox, Game Bar, Microsoft Store, Fotos, Calculadora, Paint e apps de driver nunca aparecem.
  Nada vem marcado; cada removido fica na lista com REINSTALAR, que abre o app na Microsoft Store.

**Relatório do PC**
- **Exportar relatório também no Checkup:** o arquivo (HTML ou JSON) agora traz o resultado do Checkup junto com o hardware,
  para mandar a quem vai ajudar. Nome do PC, nome do usuário, IP, MAC e números de série nunca entram: além do filtro,
  o texto final é conferido e qualquer um desses dados que aparecer vira [removido].

**Reparar o Windows**
- **Mais fácil de achar:** atalho no Checkup e no Otimizar para o reparo (DISM e SFC).
- **Limpar componentes:** novo botão que apaga as versões antigas de partes do Windows já substituídas por atualizações
  (pasta WinSxS), como o Windows faz sozinho depois de 30 dias, e mostra quanto liberou.

**Discos**
- **Otimização dos discos (TRIM):** mostra se o TRIM está ligado e quando o Windows otimizou cada disco pela última vez.
  No SSD o botão faz só o TRIM (seguro em qualquer SSD, não desfragmenta); no HD, desfragmenta. USB, RAID e virtuais ficam de fora.

**Checkup**
- **Escolher os Hz do monitor:** quando um monitor está abaixo da taxa máxima, o aviso tem o botão ESCOLHER Hz com as
  taxas que ele aceita. Depois de trocar, o Windows pergunta se quer manter; sem resposta, volta sozinho em 15 s.

**Drivers**
- **BIOS desatualizada:** o card da placa-mãe mostra a idade da BIOS e avisa a partir de 1 ano, com o passo a passo
  seguro. O botão abre direto a página da BIOS da sua placa (MSI e ASRock) ou a busca do modelo (ASUS e Gigabyte).

**Rede**
- **DNS mais rápido:** mede o DNS que você usa e os públicos (Cloudflare, Google, Quad9, OpenDNS) a partir da sua
  conexão, indica quando vale trocar e troca com um clique; o original fica guardado para voltar.

**Em segundo plano**
- **Ícone perto do relógio:** fechar no X esconde o app; escondido ele fica leve (sem ler sensores nem medir FPS).
  Menu com Modo jogo, Alertas, Manutenção mensal, Iniciar com o Windows e Sair.
- **Manutenção mensal:** uma vez por mês, com o PC tranquilo, confere o que há para limpar, driver de vídeo NVIDIA novo e
  chipset AMD novo, e avisa numa notificação só. Não faz nada sozinha; desliga no menu do ícone.
- **Iniciar com o Windows:** abre escondido 30 s depois de entrar no Windows. Usa uma cópia do app em
  C:\Program Files\MelhoraAi, pasta que só administrador altera (o app roda como administrador sem perguntar no login).
- **Alertas:** temperatura alta durante uso pesado, quedas e reinícios novos, erros de hardware e disco com sinais de falha,
  pela notificação do Windows (clicar abre a página certa).
- **Atualização em um clique:** o app confere esta página de downloads uma vez por dia; quando há versão nova, um clique no
  aviso baixa o .exe novo, confere o SHA-256 publicado aqui e reabre o app já atualizado. Para procurar na hora, clique
  na versão no rodapé do menu ou em "Procurar atualização" no ícone perto do relógio.
- **Segurança:** configurações gravadas sem risco de corromper (com cópia anterior para recuperar); o SDK da Corsair e os
  instaladores de driver ficam em C:\Program Files\MelhoraAi; DLLs do Windows e da NVIDIA só são carregadas da System32. Aberto pelo Windows ou
  pela atualização, o app extrai seus componentes gráficos em C:\Program Files\MelhoraAi\cache, não no %TEMP%; extrações
  de versões antigas (~30 MB cada) são apagadas.
- **Tempo de inicialização (Inicialização):** quanto o Windows leva para ligar (até a área de trabalho e até ficar livre) e
  quais programas, serviços e drivers ele registrou demorando mais que o normal; os programas aparecem marcados na lista.
- **Histórico de temperatura (Painel):** gráfico de 24 h, 7 ou 30 dias do processador e da placa de vídeo, picos, tempo
  acima do limite e aviso quando o PC passa a esquentar mais em uso pesado (poeira, pasta térmica). Grava só quando o app
  já lê os sensores (janela aberta ou jogo com ele perto do relógio) e fica só no PC.
- **Antes/depois de cada ajuste (Sessão de jogo):** ao gravar o mesmo jogo de novo, diz se MELHOROU, PIOROU ou ficou SEM
  DIFERENÇA REAL (menos de 5% é variação normal) e o que mudou entre as duas: ajustes do app, Modo jogo, limpeza de shaders,
  driver da placa de vídeo e velocidade da RAM (pega também XMP ligado na BIOS e driver instalado fora do app).
- **Ponto de restauração (opcional):** botão para criar na hora e opção, desligada por padrão, de criar um antes de aplicar
  ajustes do Windows (Otimização e memória virtual do Checkup).
- **Ping para servidores de jogos (Rede):** ping, variação e perda até cada região da Valve (CS2, Dota 2, Deadlock) e do
  Fortnite, com a melhor região para você.
- **Limpeza de disco (MELHORA OTIMIZA):** mede antes e apaga só o marcado: temporários, restos do Windows Update, lixeira
  e cache de shaders (DirectX, NVIDIA, AMD, Intel), que resolve engasgos que começaram depois de atualizar o driver.
- **Relatório sem dados pessoais:** nome do computador, números de série e endereços de rede ficam fora do relatório exportado.

**Diagnóstico e ajustes**
- Quedas e reinícios, Memória RAM (XMP, dual channel, pentes diferentes, memória virtual), Checkup com botões de solução e
  Assistente UV/OC para NVIDIA e AMD (inclusive o caminho "Esquenta demais").

## Novidades da v0.17

**Correções e melhorias pedidas pela comunidade**
- **Clock da CPU (#13):** a Visão Geral, o overlay e o RESET BENCH agora mostram o clock dos núcleos que estão trabalhando
  (carga a partir de 10%), como o Gerenciador de Tarefas, em vez da média de todos os núcleos, que caía por causa dos parados.
- **Stress test (#7):** o registro agora é redimensionável (arraste a divisória entre o gráfico e o registro) e mostra CPU, GPU e RAM da máquina.
- **Sistema (#7):** a data de instalação do Windows aparece em Sistema operacional, e Placa-mãe e BIOS ganhou o bloco
  "Computador / notebook" com fabricante, modelo, família e SKU (útil em notebooks Acer Nitro e outros que só trazem um código na placa-mãe).
- **Discos (#7):** novo teste de **setores defeituosos**, só leitura (modo rápido de 10% ou completo), com cancelamento.
- **Janela maximizada (#7):** não fica mais atrás da barra de tarefas, em qualquer lado da tela.
- **Segurança (#5):** `SECURITY.md` com canal privado para relatar vulnerabilidades, e `SHA256SUMS.txt` em cada release.
- **Windows 32 bits (#6):** as releases trazem também `ResetExplode-x86.exe` (experimental: sensores de CPU, ray tracing e
  iluminação Corsair podem não estar disponíveis em 32 bits).

## Novidades da v0.16

**Nova página · RESET FERRAMENTAS › Inicialização**
- Lista os programas que abrem junto com o Windows: chaves Run do registro (usuário, todos os usuários, 32 e 64 bits)
  e pastas Inicializar, com descrição, fabricante e aviso quando o arquivo do programa não existe mais.
- Interruptor para ativar/desativar, igual ao Gerenciador de Tarefas: a entrada continua lá e pode ser religada.
- Botão **REMOVER** com confirmação; o programa continua instalado e tudo pode ser desfeito em **Restaurar removidos**.

**Nova página · RESET FERRAMENTAS › Instalar apps**
- Os essenciais depois de formatar o PC: Steam, Google Chrome, Discord, Lightshot, 7-Zip, WinRAR e VLC.
- Instala pelo winget (instalador de pacotes da Microsoft que já vem no Windows): versão oficial mais recente,
  sem janelas, um app de cada vez, com o resultado de cada um na lista.
- Mostra o que já está instalado; se o winget ainda não existir (PC recém-formatado), um botão abre a Microsoft Store
  para atualizar o "Instalador de Aplicativo".

**Nova categoria · RESET MAKER** (Arduino, ESP32 e conversores USB-serial)
- **Portas COM**: a limpeza de dispositivos fantasmas e de números COM presos saiu de Otimização e ganhou página própria.
- **Drivers seriais**: diagnóstico das placas com CH340/CH341, CP2102/CP210x, FTDI, Prolific PL2303 e Arduino
  (sem driver, código 10, código 43, FTDI falsificado travado em PID 0000), com a orientação de cada caso.
- **REINSTALAR** remove o dispositivo e faz o Windows detectar de novo com o melhor driver.
- Lista as versões de driver guardadas no Windows para cada chip, com **REMOVER** (backup antes): volta para uma versão
  anterior quando a nova não funciona com clones, ou desinstala de vez. **Restaurar removidos** desfaz.
- **Drivers incluídos no app**: CH340 4.0, CP210x 11.6, FTDI 2.12.36.20 e Arduino, oficiais e assinados, instalam sem internet
  (ideal logo depois de formatar), com a placa conectada ou não. Também abre a página oficial de cada fabricante.
- **Arduino IDE**: instalar/atualizar pelo winget, fechar programas que prendem a porta COM e limpar o cache de índices
  quando a IDE trava em "Downloading index".

**Novo benchmark · Ray tracing (GPU)**
- Teste em Direct3D 12 com DXR 1.1 que usa os núcleos de ray tracing (RTX 20+, Radeon RX 6000+, Intel Arc): 4 mil objetos,
  reflexos de reflexos, sombras suaves, oclusão de ambiente e iluminação indireta, com a cena refeita a cada frame.
- Feito para comparar com confiança: aquecimento sem medir, 3 passadas iguais, nota pela mediana e variação entre passadas
  (selo de "resultado confiável" abaixo de 3%); tempo de frame medido pelo relógio da própria GPU.
- Presets Normal, Alta e Extrema em 1080p, 1440p e 4K; histórico comparando só resultados do mesmo preset e resolução.
- Referência: RX 9070, Alta 1440p = 878 pts (87,8 FPS), variação 0,5%.

**Overlay personalizável**
- Na aba Overlay, escolha o que aparece: FPS, frametime, 1% low, gráfico; GPU (uso, temperatura, hotspot, clock do núcleo,
  clock da memória, consumo, tensão, ventoinha, limitador NVIDIA); VRAM (usada, %, temperatura); CPU (uso, núcleo mais
  ocupado, temperatura, clock médio, clock máximo, consumo); RAM (GB, %); nome do jogo e hora. Atalhos SÓ FPS, PADRÃO e TUDO.
- Cada componente vira uma linha só com os itens escolhidos; a escolha fica salva e vale na hora.

**RESET JOGOS**
- Novo atalho em Extras: **-allow_third_party_software** (CS2), que libera captura de jogo do OBS, ReShade e overlays
  bloqueados pelo modo confiável; o aviso sobre o Fator de Confiança aparece ao passar o mouse.

**Abertura mais rápida**
- A janela aparece em ~0,5 s (antes ~4,6 s). Informações do sistema, sensores e placa de vídeo carregam em paralelo,
  em segundo plano, e cada página é preenchida quando a sua parte fica pronta.
- O aviso "sem sensor da CPU" não aparece mais por engano enquanto o hardware ainda está sendo detectado.

**Correção · Overlay de jogos**
- O overlay agora fica por cima de jogos em janela sem borda que também se marcam como "sempre no topo"
  (ex.: GTA V e Cyberpunk 2077), inclusive depois de Alt+Tab.
- Aparece no monitor onde o jogo está, não só no monitor principal.
