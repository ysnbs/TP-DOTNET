# TP4 – Architecture en couches, Repository générique et Identity

**Dépôt :** https://github.com/ysnbs/TP-DOTNET (dossier `TP4/`, les TP1 à TP3 sont dans `TP1-2-3/`)

Fil conducteur : « Un utilisateur connecté loue un film disponible ; l'administrateur gère le catalogue. »

---

## 1. Architecture

```
TP4/
├─ Controllers/    Movie, Genre, Customer, Rental, UserManagement, Statistics, Home
├─ Models/         Movie, Genre, Customer, MembershipType, Rental, MovieReview, ApplicationUser
├─ ViewModels/     MovieListItemVm, GenreCountVm, PagedResult<T>, RentalHistoryItemVm, ...
├─ Data/           CatalogDbContext (app.db), RentalDbContext (rental.db),
│                  AppIdentityDbContext (identity.db), IdentitySeeder
├─ Repositories/   IGenericRepository<T>, GenericRepository<T,TContext>, IUnitOfWork<TContext>,
│                  IMovieRepository/MovieRepository, IReviewRepository/ReviewRepository (MongoDB)
├─ Services/       IMovieService, IGenreService, ICustomerService, IRentalService, IReviewService
├─ Areas/Identity/ Register (page surchargée avec City)
└─ Views/
```

Règle de dépendance : **Controller → Service → Repository → DbContext**. Aucun contrôleur ne référence un DbContext (vérifié par `grep DbContext Controllers/` : aucun résultat). Les requêtes LINQ qui portent une règle métier sont dans les services. Les repositories exposent seulement l'accès aux données (`IQueryable<T> Query()`).

---

## 2. Réponses aux questions

### Q1 – Repository générique et deux DbContext

Avec l'enregistrement demandé par l'énoncé :

```csharp
builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
// public GenericRepository(DbContext context)
```

l'application lève cette exception à la résolution du repository :

```
System.InvalidOperationException: Unable to resolve service for type
'Microsoft.EntityFrameworkCore.DbContext' while attempting to activate
'ASPCoreFirstApp.Repositories.GenericRepository`1[ASPCoreFirstApp.Models.Movie]'.
```

**Pourquoi.** `AddDbContext<CatalogDbContext>` et `AddDbContext<RentalDbContext>` enregistrent les types dérivés, jamais la classe de base `DbContext`. Le conteneur ne trouve donc aucun service pour le paramètre `DbContext` du constructeur. Et même si `DbContext` était enregistré, il ne saurait pas lequel des deux contextes contient `Movie`, `Rental`, etc. : cette information n'existe nulle part dans le type `GenericRepository<T>`.

**Solution retenue : un paramètre de type `TContext`.**

```csharp
public class GenericRepository<T, TContext> : IGenericRepository<T>
    where T : class where TContext : DbContext
{
    public GenericRepository(TContext context) { ... }
}

builder.Services.AddScoped<IGenericRepository<Genre>,    GenericRepository<Genre, CatalogDbContext>>();
builder.Services.AddScoped<IGenericRepository<Rental>,   GenericRepository<Rental, RentalDbContext>>();
builder.Services.AddScoped<IGenericRepository<Customer>, GenericRepository<Customer, RentalDbContext>>();
builder.Services.AddScoped<IMovieRepository, MovieRepository>(); // MovieRepository : GenericRepository<Movie, CatalogDbContext>
```

**Justification.**
- Le lien entité ↔ contexte est explicite et vérifié par le compilateur : `TContext` est un type concret, donc DI sait l'injecter.
- Le code du repository n'est écrit qu'une fois.
- Les services gardent une dépendance simple vers `IGenericRepository<T>` : ils n'ont pas besoin de savoir dans quelle base se trouve l'entité.
- L'alternative « repositories spécifiques par contexte » (`CatalogRepository<T>`, `RentalRepository<T>`) fonctionne aussi, mais elle duplique la même classe une fois par contexte. Elle n'empêche pas non plus de demander `RentalRepository<Movie>`, ce qui ne plante qu'à l'exécution. Le paramètre `TContext` couvre le même besoin avec une seule classe.
- Prix à payer : l'enregistrement ne peut plus être un seul `typeof(...<>)` ouvert. Il faut une ligne par entité, et cette liste sert justement de documentation de « qui vit où ».

### Q2 – Où appeler `SaveChangesAsync()` ?

Ni dans le repository, ni directement sur le DbContext dans le service : dans un **Unit of Work** (`IUnitOfWork<TContext>`, enregistré en générique ouvert `AddScoped(typeof(IUnitOfWork<>), typeof(UnitOfWork<>))`), appelé par le service.

- Si chaque `AddAsync`/`Update` sauvegardait lui-même, une opération métier qui modifie plusieurs entités ferait plusieurs transactions, et pourrait rester à moitié écrite.
- Le service connaît la frontière de l'opération métier : il fait tous ses changements puis appelle une seule fois `_uow.SaveChangesAsync()`. Le repository ne fait que préparer les changements dans le suivi d'EF Core.
- Avec deux bases, il y a un UoW par contexte (`IUnitOfWork<CatalogDbContext>`, `IUnitOfWork<RentalDbContext>`). Cela rend visible qu'il n'existe pas de transaction commune (voir Q8 et Q10).

### Q3 – Pourquoi `IReviewRepository` n'hérite pas de `IGenericRepository<T>`

Les avis sont dans MongoDB (TP3), pas dans EF Core :
- il n'y a ni `DbContext`, ni `DbSet<T>`, ni suivi des modifications, ni `SaveChanges` : chaque `InsertOne`/`ReplaceOne` est immédiat ;
- `Update(T)` et `Remove(T)` « en mémoire » n'ont donc pas de sens ;
- la clé est un `ObjectId` (string), pas un entier ou un Guid ;
- `IQueryable<T> Query()` et `Expression<Func<T,bool>>` passent par le driver Mongo, qui ne traduit pas tout comme EF.

Hériter du générique obligerait à implémenter des méthodes trompeuses ou à lever des `NotSupportedException`, ce qui viole le principe de substitution de Liskov. `IReviewRepository` n'expose que ce dont le domaine a besoin : `GetByMovieIdAsync`, `AddAsync`.

### Q4 – Historique de location sur deux contextes

`Rental` est dans `rental.db` (RentalDbContext) et `Movie` dans `app.db` (CatalogDbContext). Ce sont deux connexions et deux fichiers SQLite différents. EF Core traduit une requête LINQ pour **un seul** contexte, donc une seule connexion. Un `join` entre `_rentalDb.Rentals` et `_catalogDb.Movies` ne peut pas devenir un seul SQL : aucune base ne voit l'autre. EF lève une erreur ou force une évaluation côté client.

**Stratégie en deux requêtes** (`RentalService.GetRentalHistoryAsync`) :
1. Lire les locations du client dans `rental.db` (`Where(CustomerId)`, `OrderByDescending(RentedAt)`).
2. Extraire les `MovieId` distincts et faire **une seule** requête catalogue : `Movies.Where(m => ids.Contains(m.Id))`, traduit en `WHERE Id IN (...)`, puis `ToDictionaryAsync(Id, Name)`.
3. Faire la jointure en mémoire avec le dictionnaire.

**Risque à éviter : le N+1.** Cela consiste à parcourir les locations et faire un `FindAsync(movieId)` pour chacune : 1 requête pour les locations + N requêtes pour les films. Avec deux requêtes, le nombre d'allers-retours est constant, quel que soit le nombre de locations. La même méthode `GetTitlesAsync` sert aussi aux requêtes 9 et 10.

### Q5 – `MovieService` en singleton

Trace obtenue en passant temporairement `AddScoped` → `AddSingleton` :

```
Program.cs (temporaire) : builder.Services.AddSingleton<IMovieService, MovieService>();
$ ASPNETCORE_ENVIRONMENT=Development dotnet run

Unhandled exception. System.AggregateException: Some services are not able to be constructed
 (Error while validating the service descriptor 'ServiceType: ASPCoreFirstApp.Services.IMovieService Lifetime: Singleton ImplementationType: ASPCoreFirstApp.Services.MovieService':
  Cannot consume scoped service 'ASPCoreFirstApp.Repositories.IMovieRepository' from singleton 'ASPCoreFirstApp.Services.IMovieService'.)
 ---> System.InvalidOperationException: Cannot consume scoped service 'ASPCoreFirstApp.Repositories.IMovieRepository' from singleton 'ASPCoreFirstApp.Services.IMovieService'.
```

`MovieService` dépend de `IMovieRepository`, qui dépend de `CatalogDbContext`, enregistré en **scoped** (une instance par requête HTTP). Un singleton est créé une fois et vit aussi longtemps que l'application. S'il recevait un DbContext, il le « capturerait » : c'est une **captive dependency**. Le même DbContext serait alors partagé par toutes les requêtes et tous les threads :
- `DbContext` n'est pas thread-safe : deux requêtes simultanées provoquent « A second operation was started on this context instance… » ;
- son cache de suivi grossit sans fin et renvoie des données périmées ;
- après le dispose d'un scope, il peut lever `ObjectDisposedException`.

En Development, ASP.NET Core active `ValidateScopes` et `ValidateOnBuild`. L'erreur est donc détectée **au démarrage** (« Cannot consume scoped service … from singleton … ») au lieu de produire des bugs aléatoires en production. Règle : un service ne doit jamais vivre plus longtemps que ses dépendances. Les services qui utilisent EF Core restent donc en `AddScoped`.

### Q6 – Où placer Identity ?

Dans un **troisième contexte dédié**, `AppIdentityDbContext : IdentityDbContext<ApplicationUser>`, stocké dans `identity.db`.
- `CatalogDbContext` gère le catalogue (films, genres) ; `RentalDbContext` gère l'activité de location (clients, abonnements, locations). Les comptes, mots de passe hachés, rôles et jetons sont une responsabilité transverse, la sécurité, qui n'appartient à aucun des deux.
- Un contexte séparé garde ses propres migrations (`Migrations/Identity`) : faire évoluer Identity ne touche pas aux schémas métier, et inversement.
- La base des comptes peut être isolée, sauvegardée et protégée différemment des données métier.

`ApplicationUser.CustomerId` est un `int?` **sans contrainte de clé étrangère**, car `Customer` est dans une autre base (`rental.db`). SQLite, comme la plupart des SGBD, ne peut pas imposer une FK entre deux bases ou deux fichiers. EF Core ne peut pas non plus modéliser de relation entre deux contextes. La cohérence est assurée par le code applicatif (voir Q8).

### Q7 – Inverser `UseAuthentication()` et `UseAuthorization()`

Test réel (ordre inversé temporairement, admin connecté) :

```
Program.cs (temporaire) : app.UseAuthorization(); puis app.UseAuthentication();

Connexion admin : page finale http://localhost:5056/ ; barre de navigation : admin@movierental.local (Admin)
GET /UserManagement (cookie admin présent) : HTTP 302 -> Location: http://localhost:5056/Identity/Account/Login?ReturnUrl=%2FUserManagement
GET /Rental/MesLocations (cookie admin présent) : HTTP 302 -> Location: http://localhost:5056/Identity/Account/Login?ReturnUrl=%2FRental%2FMesLocations
GET /Movie (cookie admin présent) : HTTP 200
Navigation vers /UserManagement : page finale http://localhost:5056/Identity/Account/Login?ReturnUrl=%2FUserManagement
```

`UseAuthentication()` lit le cookie et remplit `HttpContext.User`. `UseAuthorization()` évalue `[Authorize]` à partir de ce `User`. Si on les inverse, l'autorisation s'exécute alors que `User` est encore anonyme. Résultat observé : même connecté, l'accès à une page protégée (`/Rental/MesLocations`) renvoie une **302 vers `/Identity/Account/Login`**, comme pour un anonyme. Les pages `[AllowAnonymous]` continuent de fonctionner. Détail révélateur : la barre de navigation affiche quand même « admin@movierental.local (Admin) ». En effet, `UseAuthentication()` s'exécute *après* l'autorisation et remplit `User` pour la vue, mais trop tard : l'endpoint `[Authorize]` a déjà été refusé. L'ordre correct est donc Routing → Authentication → Authorization → endpoints.

### Q8 – Inscription : deux écritures dans deux bases

L'inscription crée l'`ApplicationUser` dans `identity.db` puis le `Customer` dans `rental.db`. Il n'y a pas de transaction distribuée. Si la seconde écriture échoue, on obtient un utilisateur **sans client** : il peut se connecter mais pas louer.

Deux stratégies :
1. **Compensation** : si la création du Customer échoue, on supprime l'utilisateur (`_userManager.DeleteAsync`) et on affiche une erreur. C'est simple, mais la compensation peut elle-même échouer, et l'utilisateur doit recommencer son inscription.
2. **Création paresseuse** : on accepte l'état intermédiaire. Si `CustomerId` est null au moment de la première location, le `Customer` est créé à ce moment-là, puis son id est enregistré dans l'utilisateur.

**Implémentée, la plus robuste : les deux étapes combinées avec le paresseux comme filet de sécurité.**
- Le Register tente de créer le Customer et de stocker `CustomerId`. En cas d'échec, l'erreur est journalisée et l'utilisateur est conservé.
- `RentalController.Louer` appelle `RentalService.RentForUserAsync`, qui passe par `EnsureCustomerAsync` : le Customer est créé s'il manque, puis `CustomerId` est enregistré via `UserManager.UpdateAsync`.

Test : `CustomerId` d'un utilisateur remis à NULL dans `identity.db`, puis location :

```
Q8 - création paresseuse : CustomerId de bob1797879404@test.com remis à NULL dans identity.db
Location par ce client : succès = True, page finale = http://localhost:5056/Rental/MesLocations
CustomerId après la location : 9
Log : Customer 9 created lazily for user f8fe04c7-2e2a-4870-8420-213e257febdd
```

Le système converge donc toujours vers un état cohérent, sans dépendre d'une compensation qui pourrait échouer.

### Q9 – Non connecté vs connecté sans le bon rôle

Mesuré sans suivre les redirections :

```
[Q9] anonyme GET /Genre/Create : HTTP 302 -> Location: http://localhost:5056/Identity/Account/Login?ReturnUrl=%2FGenre%2FCreate
[Q9] client GET /Genre/Create : HTTP 302 -> Location: http://localhost:5056/Identity/Account/AccessDenied?ReturnUrl=%2FGenre%2FCreate
```

| Cas | Réponse HTTP (authentification par cookie) |
|---|---|
| Anonyme sur `[Authorize(Roles="Admin")]` | **302** → `/Identity/Account/Login?ReturnUrl=%2FGenre%2FCreate` (challenge, l'équivalent de 401) |
| Connecté avec le rôle Customer sur la même action | **302** → `/Identity/Account/AccessDenied?ReturnUrl=%2FGenre%2FCreate` (forbid, l'équivalent de 403), la page AccessDenied répond 200 |

Le handler de cookies d'Identity transforme 401 et 403 en redirections. Une API JWT renverrait directement **401** dans le premier cas et **403** dans le second.

### Q10 – Concurrence : deux clients louent le même film

**Scénario sans protection** (film n°1 disponible) :

| t | Client A | Client B |
|---|---|---|
| 1 | lit Movie 1 : `IsAvailable = true` | |
| 2 | | lit Movie 1 : `IsAvailable = true` |
| 3 | `IsAvailable = false`, `UPDATE Movies SET IsAvailable=0 WHERE Id=1` (1 ligne) | |
| 4 | | même `UPDATE … WHERE Id=1` (1 ligne, aucune erreur) |
| 5 | INSERT Rental (A, film 1) | INSERT Rental (B, film 1) |

Les deux vérifications passent avant toute écriture : le film est loué **deux fois**.

**Protection** : `[ConcurrencyCheck]` sur `Movie.IsAvailable`. SQLite n'a pas de `rowversion` généré par la base, et `IsAvailable` est exactement la donnée disputée. EF ajoute la valeur lue à la clause WHERE :

```sql
UPDATE "Movies" SET "IsAvailable" = @p0 WHERE "Id" = @p1 AND "IsAvailable" = @p2;  -- @p2 = 1
```

À t=4, l'UPDATE de B affecte **0 ligne**. EF lève alors `DbUpdateConcurrencyException`. Le service l'intercepte, **ne crée pas de Rental** et renvoie le message métier « Ce film vient d'être loué par un autre client. », affiché après la redirection. Le catalogue est écrit **avant** la location : le `UPDATE … AND IsAvailable = 1` fait office de verrou optimiste, et la location n'est insérée que s'il a réussi. Si l'insertion de la location échoue ensuite, le film est remis disponible (compensation).

SQL réellement exécuté (log EF Core) :

```
SQL exécuté par EF Core (log Development) lors d'une location, grâce à [ConcurrencyCheck] sur Movie.IsAvailable :

UPDATE "Movies" SET "IsAvailable" = @p0
WHERE "Id" = @p1 AND "IsAvailable" = @p2
RETURNING 1;

(@p0 = false, @p1 = id du film, @p2 = valeur d'origine lue = true)
```

Rejeu déterministe de deux locations simultanées (deux DbContext, action admin `/Statistics/Concurrency`) :

```
t1  Client A lit le film 5 : IsAvailable = True
t2  Client B lit le film 5 : IsAvailable = True
t3  Client A : UPDATE Movies SET IsAvailable = 0 WHERE Id = @id AND IsAvailable = 1 -> 1 ligne, location acceptée
t4  Client B : même UPDATE -> 0 ligne -> DbUpdateConcurrencyException
    The database operation was expected to affect 1 row(s), but actually affected 0 row(s); data may have been modified or deleted since entities were loaded.
    Réponse au client B : « Ce film vient d'être loué par un autre client. » (aucune location créée)
Fin de la démonstration : le film est remis à disposition.
```

### Q11 – Lecture de la location d'un autre client

**Faille** : la première version de `Rental/Details/{id}` chargeait la location par son id seulement. Connecté en tant que client B, il suffisait de remplacer l'id dans l'URL (`/Rental/Details/1`) pour afficher la location du client A : film, date, nom et e-mail.

**Classe de vulnérabilité** : **IDOR** (Insecure Direct Object Reference), qui relève du **Broken Access Control**, n°1 du OWASP Top 10 2021 (A01). `[Authorize]` vérifie seulement *qui* est connecté, pas *à qui* appartient la ressource.

**Correction** (côté service, pour que toute nouvelle action en profite) : `RentalService.GetDetailsForCustomerAsync(rentalId, customerId)` filtre sur `r.Id == rentalId && r.CustomerId == customerId`. Le contrôleur ne passe que l'id de l'utilisateur connecté (`_userManager.GetUserId(User)`), jamais un id client venant de la requête. `GetDetailsForUserAsync` en déduit le `CustomerId`. Si le résultat est `null`, le contrôleur renvoie **404**, et non 403, pour ne pas confirmer l'existence de la location.

**Avant correction** (commit « Partie II ») :

```
[Q11] client A (alice1797879404@test.com) a créé la location n°2
[Q11] client B (bob1797879404@test.com) GET /Rental/Details/2 : HTTP 200, client affiché : alice1797879404@test.com (alice1797879404@test.com)
```

![Q11 avant correction](screens/Q11_avant_correction.png)

**Après correction** (commit « Q11 ») :

```
[Q11] client A (alice1797879461@test.com) a créé la location n°3
[Q11] client B (bob1797879461@test.com) GET /Rental/Details/3 : HTTP 404, client affiché : (rien)
```

![Q11 après correction : 404](screens/Q11_apres_correction.png)

---

## 3. SQL généré (requête n°4)

`GetAvailableByGenrePagedAsync(genreId, page, pageSize)` : films disponibles d'un genre, triés par nom, paginés. Obtenu avec `ToQueryString()` (page Statistiques, genre Science-fiction, page 3, taille 2) :

![Page Statistiques](screens/statistiques_sql.png)


```sql
.param set @__genreId_0 '3F2B8C4E-5A1D-4E7B-9C60-1D2E3F4A5B6C'

.param set @__p_2 2

.param set @__p_1 4



SELECT "t"."Id", "t"."GenreId", "t"."IsAvailable", "t"."Name", "g"."Id", "g"."Name"

FROM (

    SELECT "m"."Id", "m"."GenreId", "m"."IsAvailable", "m"."Name"

    FROM "Movies" AS "m"

    WHERE "m"."IsAvailable" AND "m"."GenreId" = @__genreId_0

    ORDER BY "m"."Name"

    LIMIT @__p_2 OFFSET @__p_1

) AS "t"

LEFT JOIN "Genres" AS "g" ON "t"."GenreId" = "g"."Id"

ORDER BY "t"."Name"
```

`Where`, `OrderBy`, `Skip` et `Take` sont tous traduits. La pagination apparaît à la fin dans la sous-requête sous la forme **`LIMIT @__p_2 OFFSET @__p_1`**, avec `@__p_2 = 2` (`Take(pageSize)`) et `@__p_1 = 4` (`Skip((page-1)*pageSize)`). EF pagine d'abord dans une sous-requête, puis fait la jointure `Genres` de l'`Include` sur la page seulement. Seules les lignes de la page demandée sortent de la base.

**Version avec `ToList()` trop tôt** :

```csharp
_movies.Query().Include(m => m.Genre).ToList()   // exécution immédiate
       .Where(...).OrderBy(...).Skip(...).Take(...);  // LINQ to Objects, en mémoire
```

```sql
SELECT "m"."Id", "m"."GenreId", "m"."IsAvailable", "m"."Name", "g"."Id", "g"."Name"

FROM "Movies" AS "m"

LEFT JOIN "Genres" AS "g" ON "m"."GenreId" = "g"."Id"
```

Le SQL envoyé n'a plus ni `WHERE`, ni `ORDER BY`, ni `LIMIT/OFFSET` : toute la table `Movies` (avec la jointure `Genres`) est chargée en mémoire, puis filtrée, triée et paginée en C#. Le résultat est identique, mais le coût grandit avec la taille de la table : transfert, mémoire, matérialisation des entités, et aucun index utilisé.

**Différée vs immédiate** : un `IQueryable` n'est qu'un arbre d'expressions. Rien n'est exécuté tant qu'un opérateur « terminal » (`ToList`, `ToListAsync`, `Count`, `First`, `foreach`…) n'est pas appelé. Tout ce qui est composé avant est traduit en SQL ; tout ce qui vient après `ToList()` s'exécute en mémoire.

---

## 4. Tables Identity

Migration `InitialIdentity` appliquée (`identity.db`). Relevé fait avec sqlite3 :

```
Tables Identity (identity.db) :
  AspNetRoleClaims
  AspNetRoles
  AspNetUserClaims
  AspNetUserLogins
  AspNetUserRoles
  AspNetUserTokens
  AspNetUsers

Colonnes de AspNetUsers :
  Id TEXT
  City TEXT
  CustomerId INTEGER
  UserName TEXT
  NormalizedUserName TEXT
  Email TEXT
  NormalizedEmail TEXT
  EmailConfirmed INTEGER
  PasswordHash TEXT
  SecurityStamp TEXT
  ConcurrencyStamp TEXT
  PhoneNumber TEXT
  PhoneNumberConfirmed INTEGER
  TwoFactorEnabled INTEGER
  LockoutEnd TEXT
  LockoutEnabled INTEGER
  AccessFailedCount INTEGER

Extrait AspNetUsers (Email, City, CustomerId) :
  ('admin@movierental.local', 'Tunis', None)
  ('alice1797879404@test.com', 'Sousse', 4)
  ('alice1797879461@test.com', 'Sousse', 6)
  ('bob1797879404@test.com', 'Bizerte', 5)

Rôles (nom, nb utilisateurs) :
  ('Admin', 1)
  ('Customer', 6)
```

### II.3 – Rôles, admin et secrets

Au démarrage, `IdentitySeeder` crée les rôles **Admin** et **Customer** et le compte admin s'ils manquent. L'e-mail de l'admin est dans `appsettings.json` ; le **mot de passe n'est ni dans le code ni dans un fichier versionné**. Il est stocké dans les User Secrets (`%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json`, hors du dépôt) :

```
dotnet user-secrets init
dotnet user-secrets set "AdminUser:Password" "<mot de passe>"
```

et lu comme n'importe quelle clé de configuration (les User Secrets sont chargés automatiquement en Development) :

```csharp
var password = config["AdminUser:Password"];   // ou variable d'environnement AdminUser__Password
if (string.IsNullOrWhiteSpace(password)) { logger.LogWarning("... no admin account seeded"); return; }
```

Politique de mot de passe (`Configure<IdentityOptions>`) : 8 caractères minimum, au moins un chiffre, une majuscule et une minuscule. Test : `abcdefgh` est refusé avec « Passwords must have at least one digit » et « … at least one uppercase ».

---

## 5. Partie III – Scénario

| N° | Scénario | Résultat attendu |
|---|---|---|
| 1 | Anonyme ouvre le catalogue | Liste affichée, pas de lien « Mes locations » |
| 2 | Anonyme tente `/Rental/MesLocations` | Redirection vers la connexion |
| 3 | Inscription avec ville | Utilisateur + client créés |
| 4 | Client loue un film disponible | Location créée, film indisponible |
| 5 | Même client loue le même film | Refus avec message métier |
| 6 | Client tente `Genre/Create` | Accès refusé |
| 7 | Admin crée un genre | Succès |
| 8 | Admin ouvre la liste des utilisateurs | E-mails et villes affichés |

Trace obtenue (une ligne par scénario, script Playwright `docs/scripts/scenario_screens.py`) :

```
[1] GET /Movie (anonyme) -> HTTP 200, lien 'Mes locations' visible : False
[2] GET /Rental/MesLocations (anonyme) -> HTTP 302 Location: http://localhost:5056/Identity/Account/Login?ReturnUrl=%2FRental%2FMesLocations ; page finale : http://localhost:5056/Identity/Account/Login?ReturnUrl=%2FRental%2FMesLocations
[3] POST /Identity/Account/Register (client1797879359@test.com, ville=Sfax) -> page finale : http://localhost:5056/, connecté : True
[4] POST /Rental/Louer/1 -> redirigé vers Mes locations, film 1 encore louable : False
[5] POST /Rental/Louer/1 (deuxième fois) -> page finale : http://localhost:5056/Movie/Details/1, message : Ce film est déjà loué : il n'est plus disponible.
[6] GET /Genre/Create (client) -> HTTP 302 Location: http://localhost:5056/Identity/Account/AccessDenied?ReturnUrl=%2FGenre%2FCreate ; page finale : http://localhost:5056/Identity/Account/AccessDenied?ReturnUrl=%2FGenre%2FCreate
[7] POST /Genre/Create ('Documentaire 9378', admin) -> page finale : http://localhost:5056/Genre, genre listé : True
[8] GET /UserManagement (admin) -> HTTP 200, client1797879359@test.com listé : True, ville Sfax affichée : True
```

Le client du scénario 3 a reçu le Customer n°3 dès l'inscription (colonne « Client n° » de la capture 8).

### Scénario 1 – Anonyme ouvre le catalogue

![Scénario 1](screens/01_catalogue_anonyme.png)

### Scénario 2 – Anonyme tente `/Rental/MesLocations`

![Scénario 2](screens/02_meslocations_anonyme_redirect.png)

### Scénario 3 – Inscription avec ville

![Scénario 3](screens/03_inscription_formulaire.png)

![Scénario 3](screens/03_inscription.png)

### Scénario 4 – Client loue un film disponible

![Scénario 4](screens/04_location_ok.png)

![Scénario 4](screens/04_film_indisponible.png)

### Scénario 5 – Même client loue le même film

![Scénario 5](screens/05_location_refusee.png)

### Scénario 6 – Client tente `Genre/Create`

![Scénario 6](screens/06_client_genre_create_refuse.png)

### Scénario 7 – Admin crée un genre

![Scénario 7](screens/07_admin_cree_genre.png)

### Scénario 8 – Admin ouvre la liste des utilisateurs

![Scénario 8](screens/08_admin_utilisateurs.png)


---

## 6. Ce qui n'a pas marché et comment je l'ai résolu

| Problème | Résolution |
|---|---|
| `InvalidOperationException: Unable to resolve service for type DbContext` avec le repository générique ouvert (Q1) | `GenericRepository<T, TContext>` + un enregistrement explicite par entité |
| Migrations héritées incohérentes : migrations racine liées à l'ancien `ApplicationDbContext`, dossier `Catalog` sans snapshot | Migrations supprimées et régénérées proprement, une par contexte (`Migrations/Catalog`, `Rental`, `Identity`), appliquées au démarrage par `MigrateAsync()` |
| Le formulaire Edit ne poste pas `IsAvailable` : un `Update(movie)` aveugle rendait de nouveau disponible un film loué | `MovieService.UpdateAsync` recharge l'entité et ne copie que `Name` et `GenreId` |
| MongoDB non démarré : chaque page de détails bloquait environ 30 s (timeout de sélection du serveur) | `ServerSelectionTimeout = 3 s` et affichage dégradé « avis indisponibles » (avertissement journalisé) |
| Avertissements NuGet de vulnérabilités (`SQLitePCLRaw.lib.e_sqlite3` 2.1.6, `Azure.Identity`/`Microsoft.Identity.Client` tirés par le provider SqlServer inutilisé) | Suppression du package `Microsoft.EntityFrameworkCore.SqlServer` et d'`Azure.Identity`, `SQLitePCLRaw.bundle_e_sqlite3` épinglé en 2.1.14 (la 2.1.11 était encore signalée) : build sans aucun avertissement |
| `dotnet-aspnet-codegenerator` non installé : impossible de scaffolder Identity | Page `Areas/Identity/Pages/Account/Register.cshtml(.cs)` écrite à la main, à l'identique du scaffold, avec `City` ajouté à `InputModel`, à la vue et à `OnPostAsync` ; Login et Logout viennent d'Identity UI |
| `HasDefaultSchema("rental")` hérité du TP3 : avertissement « SQLite does not support schemas » à chaque migration | Ligne supprimée (sans effet sous SQLite) |
| Premier lancement après `migrations add` avec `--no-build` : « no such table: Customers » | Le binaire ne contenait pas encore la nouvelle migration : rebuild avant `dotnet run` |
| Script de capture : sur Genre/Create, `button[type=submit]` cliquait sur le bouton « Déconnexion » de la barre de navigation | Sélecteur limité au contenu (`main button[type=submit]`) |
