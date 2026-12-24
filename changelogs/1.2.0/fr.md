Vous utilisez une copie portable ? N'installez pas cette mise à jour d'ici : elle ajouterait un deuxième SIC! à votre ordinateur. Téléchargez l'archive ZIP portable sur le site de SIC!, fermez SIC!, supprimez tout le contenu de son dossier sauf userdata, puis décompressez-y l'archive.

1. Nouveautés
   - Préréglages : enregistrez un format et des paramètres de redimensionnement sous un nom, par exemple « Blog », puis choisissez-les dans Convertir > Préréglages. En ligne de commande, utilisez --preset.
   - SIC! peut être installé et mis à jour avec WinGet.

2. Améliorations
   - SIC! n'a plus besoin de .NET. Si vous avez installé .NET 10 Desktop Runtime uniquement pour SIC!, vous pouvez le désinstaller. Merci à Quin Gillespie d'avoir fait passer SIC! à WxKit.
   - Les lecteurs d'écran lisent désormais toutes les colonnes de la liste des images, et plus seulement le nom du fichier, et les menus sont des menus Windows standard.
   - L'installateur et SIC! sont signés numériquement : Windows affiche donc Oire Software comme éditeur. Windows SmartScreen peut encore afficher un avertissement pendant quelque temps.
   - Si vous relancez SIC!, la fenêtre déjà ouverte passe au premier plan au lieu qu'une deuxième s'ouvre.
   - S'il reste des images dans la file, SIC! demande confirmation avant de se fermer pour installer une mise à jour.

3. Corrections
   - Les images qui ne sont pas carrées, par exemple 300x200, sont enregistrées en ICO avec les bonnes dimensions.
   - Les icônes ajoutées par lien, comme le favicon.ico d'un site, ne sont plus refusées.
   - Une copie portable déplacée dans un autre dossier ou sur un autre lecteur enregistre les fichiers dans son propre dossier Converted.
   - En ligne de commande, SIC! n'oublie plus votre dossier de sortie lorsque son lecteur est débranché.

La liste complète des changements, avec les liens, se trouve sur la page GitHub de SIC!.
