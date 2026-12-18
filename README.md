# Hardware Monitor

Transforme um tablet Android em um painel para o PC. Acompanhe o hardware em tempo real, controle a reprodução, ajuste o som do Windows e gerencie o microfone e o áudio do Discord pelo cabo USB.

![Hardware Monitor em um tablet com relógio, clima, gráficos de CPU, GPU, memória e rede, player e controles rápidos](docs/dashboard.png)

*Captura do app no emulador com dados de demonstração, localização simulada e microfone do Discord silenciado. Os controles do Discord dependem de autorização RPC.*

O app é nativo em Kotlin e Jetpack Compose. Ele mantém a tela ligada em primeiro plano e usa o relógio do tablet. O servidor .NET 10 fica na bandeja do Windows e inicia a coleta de hardware após o pareamento.

## Início rápido

Use Windows 10 2004 ou posterior, SDK .NET 10, JDK 17, SDK Android 36.1, Build Tools 36.1.0 e Platform Tools. Configure `ANDROID_HOME`, `JAVA_HOME` e deixe `adb` e `dotnet` no PATH. A primeira compilação baixa dependências.

1. Em um tablet Android 8 ou posterior, ative a depuração USB, conecte o cabo de dados e autorize o seu PC. Mantenha a depuração sem fio desligada. Conecte apenas um aparelho USB com ADB.
2. Na raiz do repositório, execute o comando abaixo no PowerShell.
3. Digite no tablet o PIN de oito dígitos exibido no terminal ou na opção **Mostrar PIN** da bandeja e toque em **Conectar**.
4. Para exibir o tempo sob o relógio, toque em **Ativar clima local** e permita a localização aproximada durante o uso. O clima independe da conexão USB.

```powershell
.\scripts\Start-Usb.ps1 -Install -StartWithWindows
```

O parâmetro `-Install` compila e instala o APK de desenvolvimento. O script abre o app e inicia o servidor em segundo plano. Omita `-StartWithWindows` para iniciar sem registrar o servidor no login.

## Bandeja do Windows

Clique com o botão direito no ícone azul do Hardware Monitor perto do relógio do Windows. Ele pode estar dentro do menu de ícones ocultos.

- **Mostrar PIN** exibe o código atual. Um clique duplo no ícone também abre o PIN.
- **Iniciar com o Windows** ativa ou desativa o início automático no login do usuário atual. A entrada `HardwareMonitor` em `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` aponta para o executável local em Release. Se mover o projeto, reative a opção no novo caminho.
- **Conectar Discord…** inicia a autorização opcional de voz.
- **Sair** encerra o servidor até a próxima inicialização. Desmarque a opção de início automático se quiser mantê-lo desligado após o login.

| Situação | Ação |
| --- | --- |
| Uso diário ou cabo reconectado | Com o servidor ativo, conecte o tablet e abra o app. O servidor refaz o túnel automaticamente com o ADB de `ANDROID_HOME`. Para iniciar manualmente, execute `.\scripts\Start-Usb.ps1`. |
| Desconectar no tablet | Toque em **USB conectado** e confirme. O servidor volta a aguardar. |
| Encerrar no PC | Execute `.\scripts\Stop-Usb.ps1`. O script encerra o executável Release deste projeto e remove o túnel se o tablet estiver conectado. |
| PIN perdido ou troca de PIN | Consulte o PIN na bandeja. Para gerar outro, encerre e reinicie o servidor. |
| Dispositivo ausente ou não autorizado | Confira `adb -d get-state`, desbloqueie o tablet e verifique a autorização de depuração. |
| Aguardando USB | Confira `adb -d reverse --list` e refaça o túnel com o script de início. |
| Atualizar os dois aplicativos | Pare o servidor antes de executar o script com `-Install` novamente. |

## Leituras e controles

O servidor envia aproximadamente uma amostra por segundo. Os gráficos guardam as últimas 60 amostras em memória. Um traço indica dado indisponível. CPU e rede usam a diferença entre amostras e precisam de uma segunda leitura.

- **CPU** usa os tempos do Windows. Temperatura e potência dependem de sensores compatíveis publicados via WMI por uma instância do LibreHardwareMonitor. O servidor procura o provedor a cada minuto quando ele está ausente e consulta os sensores disponíveis a cada três segundos. Nenhum driver é instalado pelo projeto.
- **GPU** mostra o uso do mecanismo mais ocupado da placa, seguindo o [critério do Gerenciador de Tarefas](https://devblogs.microsoft.com/directx/gpus-in-the-task-manager/). O servidor soma os contadores dos processos por mecanismo, incluindo 3D, cópia e decodificação de vídeo. Os intervalos de amostragem podem variar um pouco entre os dois painéis. A temperatura e a potência vêm da primeira GPU NVIDIA via NVML. Na primeira amostra, quando os contadores do Windows estão indisponíveis ou quando há mais de uma placa NVIDIA e a identificação é ambígua, o uso também vem da NVML.
- **Memória** corresponde à RAM física usada e total em GiB. **Rede** soma os contadores das interfaces ativas, excluindo loopback e túneis. Interfaces virtuais podem contabilizar o mesmo tráfego mais de uma vez. A curva azul indica download e a cinza, upload. A escala de rede acompanha o pico da janela.
- **Mídia** mostra a sessão escolhida pelo Windows. Os controles anterior, reproduzir/pausar e próximo ficam disponíveis conforme o player. O MVP não cataloga nem altera arquivos. O servidor roda no usuário conectado para alcançar a sessão de mídia.
- **Volume** controla de 0 a 100% a sessão do aplicativo no mixer do Windows. Arraste e solte para aplicar. O volume geral do PC é preservado. Abas do mesmo navegador podem compartilhar uma sessão. Se não houver uma única sessão identificável para o player, o controle fica indisponível. O servidor confere a sessão de novo antes de aceitar o ajuste.

## Controles rápidos

O azul `#0746D9` indica som ativo. O vermelho e o ícone riscado indicam silêncio confirmado. Cinza significa que o controle está indisponível.

| Controle | O que muda |
| --- | --- |
| Microfone do Discord | Ativa ou silencia o próprio microfone dentro do Discord. |
| Áudio do Discord | Ativa ou desativa a função de ensurdecer do Discord. O próprio Discord pode silenciar o microfone ao ensurdecer. |
| Som do PC | Silencia ou reativa a saída padrão do Windows, preservando o nível do volume. |
| Volume do sistema | Ajusta a saída padrão do Windows de 0 a 100%. |
| Player | Alterna reprodução e pausa, muda de faixa e controla o volume do aplicativo em reprodução. |

### Discord RPC opcional

O restante do painel funciona sem Discord. A integração exige o Discord de desktop e um aplicativo OAuth público autorizado a usar `rpc`, `rpc.voice.read` e `rpc.voice.write`. O Discord restringe esses [escopos de voz](https://docs.discord.com/developers/topics/oauth2#shared-resources-oauth2-scopes) e pode exigir que a conta seja uma testadora autorizada. Criar um Application ID por si só não garante acesso.

1. Confira as permissões e a configuração de cliente público no [Discord Developer Portal](https://discord.com/developers/applications).
2. Abra o Discord no PC. Na bandeja do Hardware Monitor, escolha **Conectar Discord…** e informe somente o **Application ID** público.
3. Autorize a conexão no Discord. Os botões ficam disponíveis depois que o servidor consegue ler o estado de voz.

O servidor usa [RPC por IPC local](https://docs.discord.com/developers/topics/rpc), OAuth com PKCE e os comandos `GET_VOICE_SETTINGS` e `SET_VOICE_SETTINGS`. Se o Discord emitir um token de renovação, ele é protegido com DPAPI para o usuário atual e fica em `HKCU\Software\HardwareMonitor`. **Desconectar Discord** ou **Desvincular Discord** remove o token local. A revogação do acesso pode ser feita também nos aplicativos autorizados do Discord. Nunca coloque tokens ou segredos no repositório.

O Discord pode restaurar as configurações de voz ao desconectar a sessão RPC. Confirme o estado do microfone no próprio Discord ao encerrar o servidor.

## Clima e privacidade

O Android usa a localização aproximada em primeiro plano e o [Geocoder do Android](https://developer.android.com/reference/android/location/Geocoder) para identificar o município. A consulta de temperatura, condição do tempo e período do dia usa [Open-Meteo](https://open-meteo.com/) por HTTPS com coordenadas arredondadas a duas casas decimais. O tablet precisa de internet para essa função. As coordenadas não são gravadas pelo aplicativo nem enviadas ao servidor do PC.

O app atualiza o clima ao voltar à tela e a cada 15 minutos enquanto visível. Em caso de falha, tenta novamente em um minuto. Se o geocodificador não retornar a cidade, a tela exibe **Local atual**. A permissão de localização pode ser revogada nos ajustes do Android sem afetar o monitor e o player.

## Arquitetura

| Caminho | Responsabilidade |
| --- | --- |
| `server/Monitor.Core` | Contratos de coleta e mídia, modelos e cálculos independentes do Windows |
| `server/Monitor.Windows` | Adaptadores de Win32, NVML, WMI e mídia WinRT |
| `server/Monitor.Host` | Composição das dependências, autenticação, limites e transporte |
| `server/Monitor.Tests` | Testes de cálculo, protocolo e integração com player simulado |
| `android/app` | Cliente USB, estado do painel, interface Compose e testes de leitura de dados |
| `scripts` | Instalação, conexão e encerramento |

## Transporte e segurança

O script usa [ADB reverse](https://android.googlesource.com/platform/packages/modules/adb/+/HEAD/docs/user/adb.1.md) com `-d` para selecionar o dispositivo USB. O Android usa o socket local abstrato `hardwaremonitor.v1` e verifica o UID do par (shell ou root). A permissão INTERNET atende à consulta do clima. O servidor aceita um cliente por vez em `127.0.0.1:47821`. Não abra a porta no firewall.

O primeiro pacote tem oito dígitos ASCII e LF. O servidor encerra a espera após quatro segundos. Um PIN incorreto resulta em `denied` seguido de LF e um segundo de espera. O PIN é aleatório por processo e fica em memória no app. Depois da autenticação, cada linha do servidor contém um objeto JSON UTF-8 com `hardware`, `media` e `commandOk`. Os comandos de transporte usam bytes individuais `P`, `T` ou `N`. O volume usa `V`, o identificador `media.volume.session` (Int32 em big-endian) e um byte entre 0 e 100. Um comando desconhecido encerra a sessão. O campo `commandOk` fica nulo quando não há resposta a um comando.

O objeto `controls` contém os estados de `system` e `discord`. O comando `Q` é seguido de um seletor e um byte de valor. Use `V` para o volume do sistema (0–100), `S` para silenciar o PC, `M` para o microfone e `D` para ensurdecer no Discord (0 desativa o silêncio, 1 ativa).

O protocolo pressupõe um PC e um tablet confiáveis. O PIN não criptografa os dados. Processos locais podem tentar acessar a porta, e o ADB concede poderes de depuração ao computador autorizado. Desative a depuração quando não precisar dela. O transporte sem fio fica para outra etapa e precisa de autenticação mútua e criptografia próprias.

## Validação

```powershell
dotnet test HardwareMonitor.slnx
Set-Location android
.\gradlew.bat :app:assembleDebug :app:testDebugUnitTest
```

O APK de teste fica em `android/app/build/outputs/apk/debug/app-debug.apk`. Para depurar o servidor, encerre a instância atual pela bandeja e execute o comando abaixo na raiz do repositório. Consulte o PIN e encerre a sessão pelo ícone da bandeja.

```powershell
dotnet run --project server/Monitor.Host
```
