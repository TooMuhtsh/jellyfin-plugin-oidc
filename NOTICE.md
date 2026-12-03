# Code repris

Cette extension est sous licence GPL 3 ou ultérieure. Elle reprend ou adapte du code de projets eux aussi sous GPL 3 :

- [9p4/jellyfin-plugin-sso](https://github.com/9p4/jellyfin-plugin-sso) pour la création des comptes, l'appel à `AuthenticateDirect` et l'écriture de la session dans le stockage de jellyfin-web.
- [K0lin/jellyfin-plugin-sso](https://github.com/K0lin/jellyfin-plugin-sso) pour le passage à Jellyfin 12 et la mise à jour des droits par `UpdatePolicyAsync`.
- [DylanLatapie/jellyfin-plugin-sso-login](https://github.com/DylanLatapie/jellyfin-plugin-sso-login) pour le lien entre la connexion et le navigateur, le code de passage à usage unique, les vérifications refaites après `AuthenticateDirect` et l'injection du bouton dans la page de login.

Chaque fichier concerné le précise en en-tête.

Dépendance livrée avec l'extension : Duende.IdentityModel.OidcClient (Apache 2.0).
