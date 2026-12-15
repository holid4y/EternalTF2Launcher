# Eternal Sync

[English](README.md)

Deixe os jogadores instalarem todos os mapas, modelos e sons do seu servidor **antes** de entrar. Seu servidor ganha a etiqueta laranja **Eternal Sync** no Eternal Launcher, vai para o topo da lista e ninguém fica esperando tela de download a cada troca de mapa.

Ele funciona em cima do FastDL que você já tem. Quem não usa o launcher continua baixando pelo jogo normalmente.

| | Download do jogo | Eternal Sync |
|---|---|---|
| Quando | Um mapa por vez, com o jogo parado esperando | Tudo de uma vez, antes de abrir o jogo |
| Arquivos ao mesmo tempo | Um | Até 36 |
| Formato | bz2 | zstd, ou bz2 se não houver |
| Validação | Nenhuma | Tamanho e SHA-256 de cada arquivo |

No nosso servidor, 3.845 arquivos (3,0 GB, 4,1 GB instalados) levaram 4 min 53 s numa internet de 100 Mbps, praticamente o máximo que ela aguenta.

## O que você precisa

- Um servidor de TF2 com SourceMod 1.12. Em versões mais antigas, compile o `eternal_sync.sp` de novo. O kit deve funcionar no TF2 Classified e no Gold Rush também, mas só usamos ele no TF2.
- Um FastDL em **https**. Qualquer hospedagem serve: nginx, Cloudflare R2, hospedagem comum.
- Python 3.9 na máquina onde ficam os arquivos do FastDL. O `zstd` é opcional, mas com ele a instalação fica menor e mais rápida.

## Instalação

1. Baixe o `eternal-sync-kit.zip` da [última versão](https://github.com/holid4y/EternalTF2Launcher/releases/latest) e copie a pasta `addons` para a pasta `tf` do seu servidor.

2. Gere a lista da pasta do FastDL, aquela que tem `maps/` e `materials/` dentro:

   ```bash
   python3 eternal-sync.py /caminho/do/fastdl --name "Meu servidor"
   ```

   Isso cria o `eternal-sync.json` e uma cópia `.zst` dos arquivos maiores. Os seus `.bz2` não são alterados. Rode de novo sempre que adicionar ou mudar arquivos: só o que mudou é lido. Se os arquivos ficam em outro lugar (R2, S3, hospedagem), envie a pasta de novo, com o `eternal-sync.json` por último.

3. Confira se está tudo no ar:

   ```bash
   python3 eternal-sync.py --check https://fastdl.exemplo.com/
   ```

4. Carregue o plugin com `sm plugins load eternal_sync` e digite `sm_sync_status`. Ele mostra o endereço que o launcher vai ler, ou o que está faltando.

Pronto. O plugin lê o `sv_downloadurl` e adiciona uma tag no seu `sv_tags`, como `esync:fastdl.exemplo.com`. Se um mapa ou uma config mudar o `sv_tags`, ele coloca a tag de volta.

## Configurações

`cfg/sourcemod/eternal_sync.cfg`:

| Cvar | Padrão | |
|---|---|---|
| `eternal_sync_url` | vazio | Endereço da pasta com o `eternal-sync.json`, se não for o `sv_downloadurl` |
| `eternal_sync_advert` | `45` | Segundos depois de entrar para avisar o jogador sobre o Eternal Sync. `0` desliga |
| `eternal_sync_site` | página do launcher | Página mostrada no `!sync` |

Os jogadores podem digitar `!sync`. Os textos ficam em `translations/eternal_sync.phrases.txt`, em inglês e português.

## Servidor atrás de um túnel ou fora da lista?

O launcher encontra os servidores em listas públicas. Se o seu fica atrás do playit.gg ou de outro túnel, ou costuma ficar vazio, ele pode não aparecer nelas. Adicione ele em [`docs/sync/servers.json`](../docs/sync/servers.json) com um pull request, ou peça no [Discord](https://discord.gg/D6sHkCYk5q), e o launcher passa a consultar o seu servidor diretamente.

## O que o launcher aceita

- Arquivos em `maps`, `materials`, `models`, `particles` e `sound`, com os tipos que o jogo usa em cada pasta. Nada de configs, executáveis ou plugins.
- Endereços https com nome de domínio. Sem IP e sem porta.
- Até 50.000 arquivos.

O jogador vê o seu domínio e o tamanho antes de baixar qualquer coisa. Os arquivos vão para a pasta `download` do próprio jogo, tudo o que não bate com o SHA-256 é descartado, e dá para remover tudo depois pelo launcher.

## Algo deu errado

| | |
|---|---|
| A etiqueta não aparece | Use `sm_sync_status`. O `sv_downloadurl` precisa começar com `https://` |
| O `sv_tags` está grande demais | A Steam guarda 127 caracteres. Tire algumas tags |
| O `--check` mostra arquivos faltando | Envie a pasta de novo, com o `eternal-sync.json` por último |
| Os jogadores recebem um arquivo antigo | Rode o `eternal-sync.py` de novo: a lista está com o SHA-256 antigo |
| Sua CDN faz cache de tudo | Não faça cache do `eternal-sync.json`. O resto pode ficar em cache para sempre, o endereço muda junto com o conteúdo |

Licença MIT, igual ao launcher.
