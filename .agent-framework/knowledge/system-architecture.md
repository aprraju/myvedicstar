# System Architecture: MyVedicStar

> This repository is public. Hosting, security setup and private repositories are described only in the private repositories.

## Purpose
Panchang, Muhurta and Kundali results for a place, date and tradition, on web and mobile.

## Shape
- **Backend:** .NET 10 modular application, the authority for all calculations.
- **Clients:** React web app and Expo mobile app in one npm workspace.

## Project choices
- Public routes use `/api/v1/...`.
- The cache is a bounded in-memory L1 with an optional PostgreSQL L2. No Redis.
