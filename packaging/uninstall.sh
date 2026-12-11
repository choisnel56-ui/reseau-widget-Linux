#!/bin/sh
# Désinstalle Widget Réseau installé avec install.sh (même utilisateur, ou sudo pour l'installation système).
set -eu

if [ "$(id -u)" -eq 0 ]; then
    dest=/opt/reseau-widget; bin=/usr/local/bin; apps=/usr/share/applications; icons=/usr/share/icons/hicolor
else
    data=${XDG_DATA_HOME:-$HOME/.local/share}
    dest=$data/reseau-widget; bin=$HOME/.local/bin; apps=$data/applications; icons=$data/icons/hicolor
fi

rm -rf "$dest"
rm -f "$bin/reseau-widget" "$apps/reseau-widget.desktop" \
      "$icons/256x256/apps/reseau-widget.png" "$icons/scalable/apps/reseau-widget.svg"
rm -f "${XDG_CONFIG_HOME:-$HOME/.config}/autostart/reseau-widget.desktop"
echo "Widget Réseau est désinstallé. Les réglages restent dans ~/.config/ReseauWidget (à supprimer si vous le souhaitez)."
