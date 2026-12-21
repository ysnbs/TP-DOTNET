## Prérequis

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- `dotnet-ef` CLI (`dotnet tool install --global dotnet-ef --version 8.0.10`)
- Instance locale **MongoDB** sur `mongodb://localhost:27017` (ex. via Docker/Podman : `docker run -d -p 27017:27017 --name mongodb mongo:latest`)

## TP4 – Lancer l'application

```bash
cd TP4
dotnet user-secrets set "AdminUser:Password" "<MotDePasse1>"   # 8+ caractères, chiffre, majuscule
dotnet run --launch-profile http                                 # http://localhost:5056
```

Les bases `app.db`, `rental.db` et `identity.db` sont créées par les migrations au démarrage ; les rôles Admin/Customer et le compte `admin@movierental.local` sont créés automatiquement.

- Compte rendu : `../Compte_Rendu_TP4.pdf` (source : `docs/COMPTE_RENDU.md`, génération : `python docs/scripts/build_pdf.py ../Compte_Rendu_TP4.pdf`)
- Scénario de la partie III : `ADMIN_PASSWORD=... python docs/scripts/scenario_screens.py`
