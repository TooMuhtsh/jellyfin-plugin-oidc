# jellyfin-plugin-oidc

Extension Jellyfin 12 qui ajoute un bouton « Se connecter avec Authentik » sur la page de login. La connexion passe par OpenID Connect, donc par ce que le fournisseur propose (chez moi, une passkey). L'accès et les droits administrateur suivent les groupes du fournisseur.

Je l'ai écrite pour mon serveur, avec Claude Code. Elle part de [9p4/jellyfin-plugin-sso](https://github.com/9p4/jellyfin-plugin-sso), archivé et resté en Jellyfin 10.11, en gardant seulement OpenID Connect et un seul fournisseur.

## Ce qu'elle fait

- Un bouton sur la page de login de l'interface web. La connexion par mot de passe et Quick Connect restent disponibles.
- Un compte Jellyfin créé à la première connexion, rattaché à l'identifiant fixe `sub` du fournisseur et jamais au nom. Renommer quelqu'un chez le fournisseur ne donne pas accès au compte d'un autre.
- Un compte Jellyfin qui existe déjà et vient de l'extension LDAP est lié tout seul à la première connexion, s'il porte le même nom. Le LDAP d'Authentik et OpenID Connect partagent le même annuaire, donc ce nom est celui que le login LDAP accepte déjà. Les autres comptes existants ne sont liés que si on l'autorise.
- Un groupe requis pour entrer (par défaut `Jellyfin`).
- Un groupe administrateur facultatif. Un compte créé par l'extension perd les droits admin à la connexion suivante s'il quitte ce groupe. Un compte qui a un mot de passe local les garde, pour qu'il reste toujours un admin de secours.
- Les comptes créés par l'extension ne peuvent pas se connecter par mot de passe.

Les applis natives (Android TV, iOS...) n'affichent pas la page web de login. Elles restent sur Quick Connect ou le mot de passe.

## Sécurité

- Flux « authorization code » avec PKCE, `state` et `nonce`, jeton d'identité vérifié avec les clés du fournisseur.
- La connexion est liée au navigateur qui l'a lancée par un cookie `HttpOnly`. La session Jellyfin est remise par un code à usage unique valable 60 secondes, lié au même cookie et passé dans le fragment de l'URL pour ne jamais finir dans un journal.
- `AuthenticateDirect` saute les contrôles du login par mot de passe. L'extension refait ceux du compte désactivé, de l'accès distant et des horaires parentaux.
- HTTPS obligatoire vers le fournisseur, 30 requêtes par minute et par adresse sur les points d'entrée publics.
- Aucune valeur venant du serveur n'est écrite dans le HTML. La page de fin de connexion a une Content-Security-Policy stricte.

## Installation

1. Télécharger le zip d'une version et le décompresser dans `<dossier de config Jellyfin>/plugins/OIDC_<version>/`.
2. Redémarrer Jellyfin.
3. Remplir la page de l'extension dans le tableau de bord.

## Réglage avec Authentik

1. Créer un fournisseur OAuth2/OpenID, type confidentiel.
2. Adresse de retour : `https://<jellyfin>/oidc/callback` (la page de l'extension l'affiche).
3. Clé de signature : un certificat, pour des jetons signés en RS256.
4. Créer l'application liée et noter son slug.
5. Dans Jellyfin :
   - Émetteur : `https://<authentik>/application/o/<slug>/`
   - Client ID et secret du fournisseur
   - Scopes : `openid profile email`. Authentik met les groupes dans le claim `groups` du scope `profile`.
   - Groupe requis et groupe administrateur

Si Jellyfin est derrière un proxy et voit une mauvaise adresse, remplir « Adresse publique de Jellyfin ».

## Compiler

SDK .NET 10 requis.

```bash
dotnet test -c Release
./scripts/package.sh   # artifacts/jellyfin-plugin-oidc_<version>.zip
```

Pour vérifier une autre version de Jellyfin 12 : `dotnet test -c Release -p:JellyfinVersion=12.4.0`.

## Licence

GPL 3 ou ultérieure. Voir [NOTICE.md](NOTICE.md) pour le code repris.
