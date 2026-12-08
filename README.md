# Sentinel — garde-fou et diagnostic de saturation SSD (Windows)

> **Phase 0 — collecteur de preuves en lecture seule.**
> Objectif : comprendre *pourquoi* un SSD Windows se remplit ou « décroche »
> (disque à 100 %, volume qui disparaît, BSOD), avant de réparer et de prévenir.

Sentinel est un agent natif Windows (C# / .NET 10) qui échantillonne en continu
l'état du disque et conserve un historique borné, résistant aux coupures. Il
n'écrit rien d'autre que son propre journal, et **ne supprime jamais** de fichier
en Phase 0.

![Interface Sentinel](docs/screenshot.png)

## Le problème visé

Sur certaines machines (SSD DRAM-less bon marché, contrôleur en mode RAID Intel
RST, Windows non supporté), une écriture massive (mise à jour, installation,
indexation) peut faire caler le contrôleur : le disque devient très lent, puis
**disparaît**. Windows gèle, écrit un BSOD, et au redémarrage `chkdsk` +
Windows Update remplissent le volume jusqu'à **0 octet libre**. La réparation
devient alors impossible et la réinstallation est la seule issue.

Sentinel Phase 0 capture les preuves de cette chaîne.

## Ce que fait la Phase 0

| Module | Rôle |
|---|---|
| `DriveSpaceSampler` | espace libre/total, projection « 0 octet dans X h » |
| `DiskPerformanceSampler` | débit et latence via `IOCTL_DISK_PERFORMANCE` |
| `ProcessIoSampler` | top processus écrivains (`GetProcessIoCounters`) |
| `DiskEventWatcher` | événements `disk`/`storahci`/`Kernel-Power`/BUGCHECK |
| `DiskPresenceWatcher` | disparition/réapparition PnP du disque (WMI) |
| `JsonlRingStore` | journal borné, `WriteThrough` + `Flush(true)` |
| `SentinelEngine` | orchestration, seuils, incidents |
| `SmartReader` | tentative de lecture SMART native (ATA pass-through) |

## Interface graphique (WPF)

L'application de bureau affiche en direct : espace libre, tendance et projection
de saturation, latence, débit d'écriture, top processus écrivains, incidents et
journal d'activité. Elle ne nécessite **aucun runtime .NET** une fois publiée.

```powershell
# Double-clic possible : lance (ou publie) l'interface
.\lancer-sentinel.cmd

# Ou directement l'exécutable autonome
.\dist\SentinelApp\Sentinel.App.exe
```

L'interface peut cohabiter avec le service : un **verrou inter-processus**
(`collector.lock`) garantit qu'un seul collecteur écrit. Si le service collecte
déjà, l'interface passe automatiquement en **« Veille (collecteur actif) »** et
affiche les échantillons du service en direct.

Pour démarrer automatiquement à l'ouverture de session, créez un raccourci vers
`Sentinel.App.exe` dans `shell:startup` (aucun droit administrateur requis).

## Santé des disques et gestion des processus

Deux outils sont accessibles dans la barre latérale de l'interface :

Toutes les pages s'ouvrent dans la même fenêtre. **Retour** et **Suivant** parcourent
l'historique ; **Vue d'ensemble** ramène au tableau de bord. Raccourcis :
`Alt + Gauche`, `Alt + Droite` et `Alt + Début`. La page active est mise en évidence.
Le disque sélectionné, la recherche des processus et la position du tableau de
bord sont conservés lorsqu'on change de page. Les listes de processus suspendent
leur actualisation lorsqu'elles sont masquées, sans interrompre le collecteur.

Les résultats de création de réserve, d'export de rapport et d'ouverture des données
s'affichent dans un bandeau visible et refermable. La création de réserve s'effectue
en arrière-plan pour laisser la navigation disponible.

### Santé des disques (inspiré de CrystalDiskInfo)

- Sélection d'un disque physique ; modèle, capacité, numéro de série, firmware et interface déclarée par Windows.
- Lecture manuelle des attributs SMART ATA : valeurs normalisées, pire valeur et compteurs bruts.
- Température ATA si exposée, heures de fonctionnement, secteurs réalloués/en attente/incorrigibles et erreurs CRC.
- Les compteurs d'erreurs non nuls sont signalés. Une lecture indisponible reste un diagnostic indéterminé.

La commande SMART est une lecture, même si Windows exige un handle ouvert avec
les droits lecture/écriture pour ATA pass-through. Un lancement en administrateur
peut être nécessaire. Le SMART NVMe natif n'est pas encore implémenté ; les ponts
USB et contrôleurs RAID/RST peuvent aussi bloquer ATA. La signification de certains
attributs dépend du fabricant : aucun score universel de santé n'est calculé.
Ce module ne réalise pas de benchmark CrystalDiskMark.

### Gestion des processus (inspiré de Process Lasso)

- Liste actualisée toutes les 3 secondes, filtrable par nom/PID et triable par colonne.
- CPU normalisé sur la capacité totale de la machine, mémoire résidente et priorité CPU.
- Réduction manuelle de priorité à `BelowNormal`, restauration individuelle ou globale.
- Les priorités modifiées sont conservées entre les pages et restaurées à la fermeture normale de Sentinel ; un échec est signalé.
- Identification par PID et date de création pour éviter d'agir sur un processus différent après réutilisation du PID.

Les processus non accessibles sont omis. La première mesure CPU est indisponible
jusqu'à la collecte suivante. Le module respecte une priorité déjà `Idle` et les
changements de priorité effectués entre-temps par un autre outil. Les réglages ne
sont pas persistants : ni règles automatiques de type ProBalance, ni affinité CPU,
ni plafond de débit disque ne sont implémentés. Une priorité CPU réduite n'est pas
une garantie de réduction des écritures disque. Après une fermeture forcée de
Sentinel, une priorité modifiée peut subsister jusqu'à la fin du processus.

## Démarrage rapide (CLI)

```powershell
# Prérequis : SDK .NET 10
dotnet build -c Release
dotnet test  -c Release

# Publier les exécutables autonomes (aucun runtime requis sur la machine cible)
dotnet publish src/Sentinel.Cli       -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist/SentinelCli
dotnet publish src/Sentinel.Collector -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist/SentinelCollector

# Collecte au premier plan (Ctrl+C pour arrêter)
.\sentinel.cmd collect --interval 5

# Collecte bornée (utile pour un test)
.\sentinel.cmd collect --interval 1 --duration 30

# Rapport Markdown des dernières 24 h
.\sentinel.cmd report --since 24h

# Tenter une lecture SMART (admin recommandé)
.\sentinel.cmd smart

# Réserve d'urgence de 2 Go (optionnel)
.\sentinel.cmd reserve create --size 2
```

Les données sont écrites dans `%ProgramData%\Sentinel` :
`samples.jsonl` (rotation 5 × 10 Mo) et `incidents/`.

> La réserve d'urgence écrit des données aléatoires uniques : sur certains
> volumes/SSD, des blocs nuls ou répétés ne consomment pas réellement d'espace
> (compression), ce qui rendrait la réserve inutile.
>
> Elle est créée manuellement (bouton « Créer la réserve » ou `reserve create`),
> puis **libérée automatiquement** dès que le volume passe sous 5 Go libres.

La création conserve au moins le seuil critique d'espace libre **après allocation**
(10 Go par défaut). Cette marge est revérifiée pendant l'écriture ; en cas d'échec,
Sentinel tente de supprimer le fichier partiel qu'il vient de créer. Une réserve
existante n'est jamais écrasée. Si sa taille est différente, libérez-la explicitement
avant de la recréer.

La protection d'urgence est exécutée avant l'écriture du journal, même si celui-ci
ne peut plus être enregistré. Une libération échouée est signalée et retentée au
prochain échantillon. La réserve doit être située sur le volume à protéger pour
que sa libération y rende de l'espace disponible.

## Installation en service Windows

```powershell
# En administrateur : publie en autonome et installe le service
.\scripts\install-service.cmd
```

Le script publie le collecteur en mode autonome dans `C:\ProgramData\Sentinel\app`
puis crée le service `SentinelCollector` (démarrage automatique).

Le service et l'interface peuvent tourner ensemble : le service collecte,
l'interface affiche (mode veille). Un seul processus écrit dans
`samples.jsonl`, ce qui évite tout conflit. Le script ferme l'interface avant
de démarrer le service ; rouvrez-la ensuite, elle passera en mode veille.

## Publication sur GitHub

GitHub CLI s'installe sans droits administrateur. Une fois authentifié :

```powershell
gh auth login
.\scripts\publish-github.cmd

# Dépôt privé :
.\scripts\publish-github.cmd -Name sentinel -Visibility private
```

Le script crée le dépôt, ajoute le remote `origin` et pousse la branche `main`.

## Limites honnêtes

- Un logiciel **ne répare pas** un SSD qui décroche physiquement. Sentinel le
  prouve, alerte et protège les données.
- Sans droits administrateur, la latence et le SMART peuvent être indisponibles
  (dégradation propre, signalée dans le rapport).
- Le mode RAID Intel RST masque souvent le SMART. La lecture directe est tentée
  mais peut échouer ; c'est documenté dans le rapport.

## Feuille de route

- [x] **Phase 0** — collecteur de preuves (lecture seule)
- [x] **Phase 1a** — interface WPF temps réel
- [ ] **Phase 1b** — watchdog prédictif + réserve automatique + démarrage au login
- [ ] **Phase 2** — nettoyeur sûr (dry-run + rollback) + bouclier anti-remplissage
- [ ] **Phase 3** — mode secours WinPE
- [ ] **Phase 4** — assistant de bascule RST → AHCI

## Licence

MIT — voir [LICENSE](LICENSE).
