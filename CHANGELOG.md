# Changelog

Toutes les évolutions notables de Sentinel sont documentées ici.
Format basé sur [Keep a Changelog](https://keepachangelog.com/fr/1.1.0/),
versionnement [SemVer](https://semver.org/lang/fr/).

## [Unreleased]

### Fixed
- Navigation unifiée dans une seule fenêtre, avec historique Retour/Suivant, accueil cliquable, page active et raccourcis clavier.
- Conservation des pages, recherche et tri des processus ; arrêt de leur actualisation hors de la page, sans restaurer prématurément les priorités.
- Création de réserve asynchrone et messages d'action visibles hors du journal ; suppression des doubles lancements de création.
- Contraste du texte des boutons principaux corrigé ; recherche effaçable, indication des résultats et nouvelle détection des disques.
- Commande SMART ATA : correction des registres de signature, droits d'ouverture requis et vérification du statut d'erreur du disque.
- Protection d'urgence avant l'écriture des échantillons : un journal plein ne bloque plus la libération de la réserve.
- Un échec de suppression de la réserve est signalé, sans annoncer à tort une libération réussie.
- Création de réserve avec marge d'espace libre (seuil critique pour l'interface, la CLI et le collecteur), vérifiée pendant l'écriture.
- Les réserves existantes ne sont plus tronquées ; nettoyage des fichiers partiels créés lors d'un échec.

### Added
- Refonte visuelle claire : palette ivoire/terracotta, navigation discrète, typographie éditoriale, carte d'espace libre simplifiée et journal repliable. Thème harmonisé dans les fenêtres SMART et processus.
- Fenêtre Santé des disques : inventaire matériel multi-disques et affichage détaillé des attributs SMART ATA disponibles.
- Fenêtre Gestion des processus : CPU, RAM, recherche, tri, réduction manuelle et restauration de priorité CPU.
- Protection contre la réutilisation des PID et restauration des priorités à la fermeture normale ; cinq tests de contrôle des processus.
- Tableau de bord modernisé : navigation latérale, espace disponible mis en avant, cartes de métriques, états vides et défilement sur les petits écrans.
- Tests de la réserve : création, libération, manque d'espace, fichier verrouillé et préservation des fichiers existants.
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
