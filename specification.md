# Goal
Create an MVP of people guessing web game. Focus on creating the basic functionality.

# Functional requirements
This app will be a web game where users will guess a famous person that the system is thinking of.
The app will consist of a single page with a simple interface, where users will see an avatar with a question mark face and a text input. Users will type a yes or no question about the person and will get back a response from the game. The game response will be only Yes/No/I dont know. Below the question input, users will see a history of their questions with answers, in the form of a list.
The system will have a famous person assigned each day. Every user will have to guess the same person on a specific day.
If the user guesses the person, the game will congratulate the user and the avatar will reveal the persons face and their name.
If the user guesses the wrong name, the game will simply respond with No.
Users will have the option to create an account. Having an account will allow users to see their statistics, how they compare to other users, and other basic account features.
The app will be mobile-first, but also usable on desktop.

# Technology
## Architecture
App will be deployed as a monolithic docker compose app. For local development, it will have a .NET Aspire setup.
It will consist of these containers when deployed: Frontend, backend, database.
In local development, Aspire will have these containers: Frontend, backend, database, web pgAdmin, minIO.
Only the frontend container will be accessible with public network. Other containers will only communicate with each other.
Relational database will store information about the game, game sessions, statistics, metadata,...
Image avatars will be stored in S3 object storage.
User identity will be implemented using ASP.NET Identity. Authentication will be cookie-based. Authorization will be RBAC with user and admin roles. The app will allow login with username and password.
Architecture of the application will follow organization by domain, not technical.

## Frontend
Frontend will be implemented using Angular 22. NodeJS will be the latest long term support compatible version. It will use Signals and rxjs. Ngrx will be used for state management.
The architecture will look like this:
- @core - core of application (auth, ...)
- @shared - shared components, directives, pipes, ...
- pages - pages by domain

Every component will have a clear .html, .css, .ts separation.
Wireframes are in file guess-who-wireframes.html and design material is in guess-who-design.md and guess-who-design.html.

## Backend
Backend will be implemented with ASP.NET, .NET 10, Entity Framework.
Architecture will be modular monolith with Clean Architecture.
Modules will communicate with each other via function calls. Modules will have a separate database schema, but will have the same database.
Backend development will follow Test Driven Development.

## Database
Relational database will be PostgreSQL 18.
Object storage will be S3 compatible buckets.