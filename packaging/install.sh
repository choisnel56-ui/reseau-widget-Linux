#!/bin/sh
# Installe Widget Réseau à partir de l'archive .tar.gz.
#   ./install.sh          installation pour l'utilisateur courant (sans mot de passe)
#   sudo ./install.sh     installation pour tous les utilisateurs
set -eu

here=$(cd "$(dirname "$0")" && pwd)

if [ "$(id -u)" -eq 0 ]; then
    dest=/opt/reseau-widget
    bin=/usr/local/bin
    apps=/usr/share/applications
    icons=/usr/share/icons/hicolor
else
    data=${XDG_DATA_HOME:-$HOME/.local/share}
    dest=$data/reseau-widget
    bin=$HOME/.local/bin
    apps=$data/applications
    icons=$data/icons/hicolor
fi

echo "Installation dans $dest"
rm -rf "$dest"
mkdir -p "$dest" "$bin" "$apps" "$icons/256x256/apps" "$icons/scalable/apps"
cp -R "$here/app/." "$dest/"
chmod 755 "$dest/reseau-widget"
ln -sf "$dest/reseau-widget" "$bin/reseau-widget"

cp "$here/reseau-widget.png" "$icons/256x256/apps/reseau-widget.png"
cp "$here/reseau-widget.svg" "$icons/scalable/apps/reseau-widget.svg"
# Chemin complet : ~/.local/bin n'est pas toujours dans le PATH du menu des applications.
sed "s|^Exec=.*|Exec=$dest/reseau-widget|" "$here/reseau-widget.desktop" > "$apps/reseau-widget.desktop"

command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database -q "$apps" || true
command -v gtk-update-icon-cache >/dev/null 2>&1 && gtk-update-icon-cache -q -t "$icons" || true

echo "Terminé. « Widget Réseau » est dans le menu des applications."
case ":$PATH:" in
    *":$bin:"*) echo "Commande : reseau-widget" ;;
    *) echo "Commande : $bin/reseau-widget (ou simplement « reseau-widget » après la prochaine ouverture de session)" ;;
esac
