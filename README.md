# Widget Réseau pour Linux

> Version Linux du [Widget Réseau](https://github.com/choisnel56-ui/reseau-widget) pour Windows, avec le même aspect. La page du widget Windows présente les deux versions.

Petit widget de bureau qui affiche le trafic réseau en direct : débit de réception et d'envoi, courbe de la dernière minute, temps de réponse d'Internet et programmes connectés.

![Widget Réseau pour Linux](docs/reseau-linux.png)

## Fonctions

- **Débit de réception et d'envoi**, mesuré chaque seconde sur la carte réseau qui donne accès à Internet. Une autre carte peut être choisie par clic droit.
- **Courbe des 60 dernières secondes** : réception en rouge, envoi en ambre. Le maximum de la courbe est indiqué en haut à droite.
- **Ping** : temps de connexion à Internet (Cloudflare, 1.1.1.1), mesuré toutes les 5 secondes. Le voyant passe au vert sous 40 ms, au jaune sous 100 ms, au rouge au-delà ou hors ligne.
- **Programmes connectés** : nombre de connexions ouvertes et programmes qui en ont le plus. La liste complète s'affiche au survol.
- Unité au choix : Mbit/s (comme les offres des fournisseurs d'accès) ou Mo/s (comme les téléchargements).
- Clic droit : unité, carte réseau, premier plan, opacité, démarrage automatique à l'ouverture de session, réduire, quitter.
- Largeur réglable : tirez le bord droit du widget avec la souris (le texte garde sa taille). La largeur est retenue.

### Différences avec la version Windows

- **Programmes connectés** : sans droits d'administrateur, Linux ne laisse voir que les programmes de l'utilisateur. Les connexions des services du système (mises à jour, synchronisation de l'heure…) sont comptées ensemble sous le nom « système ».
- **« Ouvrir Sonde Réseau »** : non repris dans le menu. Pour une analyse détaillée sous Linux, utilisez la [version Python de Sonde Réseau](https://github.com/choisnel56-ui/SondeReseau).

## Prérequis

- Linux 64 bits (x86-64) avec un bureau graphique (GNOME, KDE Plasma, Xfce…).
- Rien d'autre à installer : le paquet contient sa propre version de .NET.

## Installation

### Paquet Debian / Ubuntu (recommandé)

1. Téléchargez `reseau-widget_x.y.z_amd64.deb` dans la page **Releases** du dépôt.
2. Si vous le souhaitez, vérifiez son empreinte SHA-256, indiquée dans la release :
   ```bash
   sha256sum reseau-widget_1.1.0_amd64.deb
   ```
3. Installez-le :
   ```bash
   sudo apt install ./reseau-widget_1.1.0_amd64.deb
   ```

« Widget Réseau » apparaît dans le menu des applications. Pour le désinstaller : `sudo apt remove reseau-widget`.

### Archive .tar.gz (toutes distributions)

```bash
sha256sum reseau-widget-1.1.0-linux-x64.tar.gz      # à comparer avec la release
tar xzf reseau-widget-1.1.0-linux-x64.tar.gz
cd reseau-widget-1.1.0-linux-x64
./install.sh            # pour vous seul, sans mot de passe
# ou : sudo ./install.sh  pour tous les utilisateurs
```

Pour le désinstaller : `./uninstall.sh` (ou `sudo ./uninstall.sh`).

## Utilisation

- Faites glisser le widget pour le déplacer. L'épingle le garde au premier plan, le tiret le réduit et la croix le ferme.
- Les réglages (position, unité, carte réseau, opacité…) sont enregistrés dans `~/.config/ReseauWidget/settings.json`.

| Commande | Effet |
|---|---|
| `reseau-widget --snapshot` | Affiche une mesure complète dans le terminal (cartes, débit, ping, connexions), puis quitte. |
| `reseau-widget --capture <fichier.png>` | Enregistre une image du widget après 10 secondes, puis quitte. |
| `reseau-widget --version` | Affiche la version. |

Sur un bureau **Wayland** (GNOME par défaut), le widget passe par XWayland : tout fonctionne, mais certains bureaux ignorent « toujours au premier plan » ou la position enregistrée.

## Compiler depuis les sources

Prérequis : le [SDK .NET 10](https://dotnet.microsoft.com/download) (sous Linux ou Windows) et Python 3 pour les paquets.

```bash
dotnet publish ReseauWidget.csproj -c Release -r linux-x64 --self-contained -o publish/linux-x64 -p:DebugType=none -p:DebugSymbols=false
python3 packaging/build_packages.py publish/linux-x64 1.1.0 dist
```

Le script produit dans `dist/` le paquet `.deb`, l'archive `.tar.gz` et leurs empreintes SHA-256. Il n'a pas besoin de `dpkg-deb` et fonctionne aussi sous Windows.

## Technologies

- C# / .NET 10
- [Avalonia UI](https://avaloniaui.net/) pour l'interface (équivalent multiplateforme de WPF)
- Mesures lues dans le noyau Linux : `/sys/class/net` (débits), `/proc/net/route` (carte d'accès à Internet), `/proc/net/tcp` et `/proc/<pid>/fd` (programmes connectés)

## Licence

MIT : voir [LICENSE](LICENSE). Les composants tiers inclus dans les paquets sont listés dans [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
