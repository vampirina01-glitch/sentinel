# Changelog

Toutes les évolutions notables de Sentinel sont documentées ici.
Format basé sur [Keep a Changelog](https://keepachangelog.com/fr/1.1.0/),
versionnement [SemVer](https://semver.org/lang/fr/).

## [Unreleased]

### Added
- Interface graphique WPF temps réel (tableau de bord, incidents, journal).
- Verrou inter-processus : service et interface peuvent cohabiter (mode veille).
- Instance unique de l'interface (un double-clic réactive la fenêtre existante).
- Lecture partagée du journal (le rapport fonctionne pendant la collecte).
- Démarrage automatique de l'interface à l'ouverture de session.
- Publication autonome (`self-contained`) : aucun runtime .NET requis.
- Lanceurs `lancer-sentinel.cmd`, `sentinel.cmd`, `scripts\install-service.cmd`.
- Phase 0 : collecteur de preuves en lecture seule.
- Échantillonnage espace disque, débit et latence I/O.
- Détection des décrochages disque (journal Windows + PnP).
- Top processus écrivains.
- Journal JSONL borné avec écriture `WriteThrough`.
- Rapport Markdown et commandes CLI (`collect`, `report`, `smart`, `reserve`, `info`).
- Réserve d'urgence optionnelle.
