# Kursplassen API

An API for managing courses. A participant can look at available courses, register and 
see their own registrations, and cancel them. Instructors can publish and administer their own courses. The courses have limited 
capacity, and registering reserves one spot. A participant can only have one active registration per course, and they cannot
register for a course that is full. Cancelling a registration frees up their spot.

## Contents

- [Prerequisites](#prerequisites)
- [Running the solution](#running-the-solution)
- [Database setup and migrations](#database-setup-and-migrations)
- [API documentation and examples](#api-documentation-and-examples)
- [Tests](#tests)
- [Design choices](#design-choices)
- [Possible improvements](#possible-improvements)
- [Use of AI](#use-of-ai)

## Prerequisites

- .NET 10 SDK
- Docker Desktop (for the MySQL database)

## Running the solution

1. Start the database from the repository root:

   ```bash
   docker compose up -d
   ```

2. Start the API:

   ```bash
   dotnet run --project Kursplassen_Eksamen_Emne-3
   ```

3. Open Swagger at http://localhost:5053/swagger

The API runs in the Development environment through the `http` launch profile.
Use `dotnet run` or the IDE's Run button, not the compiled files directly.

The database runs in Docker on port 3307 (not MySQL's default 3306, to avoid clashing with a local MySQL). 
The connection string is in appsettings.Development.json. 
If port 3307 is already in use, change it in both docker-compose.yml ("3307:3306") and the connection string (Port=3307).

## Database setup and migrations

- I chose a code-first approach for the database, as this allowed me to write the models based on the ER diagrams, and
generate the database matching the types and constraints. I prefer this approach compared to writing the raw SQL. 
Any changes to the schema are documented in the migrations, which makes it easier to keep track. 
- The database is created and seeded automatically in Development, and the integrations tests create the same schema 
from the same model in the in-memory database.
- Manual alternative (creates the tables, without starting the API):

  ```bash
  dotnet tool install --global dotnet-ef
  dotnet ef database update --project Kursplassen_Eksamen_Emne-3
  ```

- Reset the database (deletes all data, then reseeds on the next start):

  ```bash
  docker compose down -v
  ```

## API documentation and examples

- Swagger UI: http://localhost:5053/swagger
- OpenAPI document: http://localhost:5053/openapi/v1.json
- Example requests: `Kursplassen_Eksamen_Emne-3/Kursplassen_Eksamen_Emne-3.http`

## Tests

The test data (seeded data) follows that of Vedlegg 1, and all seeded users have the password `Test1234!`.

| Name | Email | Role |
|---|---|---|
| Ida Hansen | ida@example.com | Instructor |
| Omar Ali | omar@example.com | Instructor |
| Nora Berg | nora@example.com | Participant |
| Emil Olsen | emil@example.com | Participant |
| Sara Nilsen | sara@example.com | Participant |
| Jonas Lund | jonas@example.com | Participant |


The ids for the test data are fixed, as not to deal with unique ids every time the database is seeded, when manually testing 
in the .http file.

- **Unit tests:** Covers the business rules in the services. Uses an in-memory version of the database, a fake. 
  - AuthService: The password hasher is mocked with Moq, and the configuration needed for the service is stubbed. The tests
cover registering and login, throwing 409 registering an email in use, and 401 entering a wrong email/password. The tests
  also checks the role and hashed password.
  - CourseService: Tests deleting a course with active registrations (409), and lowering the capacity below the number of
  participants (409). 
  - RegistrationService: Tests cancelling an already cancelled registration, and that canceling a registration frees up the spot. 
- **Integration tests:** Calls the API through WebApplicationFactory without the production database. They cover the public course 
  list, authentication (401), role-based authorization (403) and validation errors (400).
- **Known limitations:** 
  - Registering for a course uses a transaction in the service layer, meaning the endpoint only works on a relational database. This 
  is done to make sure a course with one spot left doesn't overfill with two simultaneous requests. Thus, some important rules 
  have no automated tests, but are instead tested manually with the .http file:
    - Registering for a full course
    - Registering for a course that has started
    - Registering twice for the same course
    - Simultaneous requests for the same course 
  - The logins are rate limited to 10 requests per minute, which also applies when the integration tests are run.

### Run unit and integration tests from the repository root:

```bash
dotnet test
```

Only unit tests:

```bash
dotnet test --filter "Category=Unit"
```

Only integration tests:

```bash
dotnet test --filter "Category=Integration"
```

### How to use the manual API tests:

- Open the `.http` file in the project folder: `Kursplassen_Eksamen_Emne-3/Kursplassen_Eksamen_Emne-3.http`
- Run the three login requests and paste each token at the top of the page at their respective places (e.g. Ida login => idaToken)
- Test the requests top to bottom. 
  - When creating a new course as Ida, paste the id at the top of the page under @newCourseId. 
  - When registering Jonas for the Python course, paste the id at the top under @jonasRegistration.

## Design choices

- **Architecture:** Using controllers, a service layer and dependency injection, to keep the business logic out of the controllers
  and DTOs for the endpoints to keep entities and sensitive fields out of the API's requests and responses. 
- **Authentication and authorization:** Login checks the email and the hashed password, and returns a JSON Web 
  Token with the user's id and role. The endpoints use the roles directly, or through the CourseOwner and RegistrationOwner 
  policies, which also checks if the user owns the course or registration.   
- **Error handling:** A global error handler which turns errors into consistent `ProblemDetails` responses, with the correct
  status code and a message. Unexpected errors return a generic 500 with no stack traces or internal details. 
- **Logging:** Structured logging with message templates, so ids are stored as separate fields. Business
  events (registrations, logins, course changes) are logged in the services, and errors centrally in the
  exception handler. No passwords, tokens or personal data are logged.
- **Health check:** `/health` checks that the API can reach its database, since the API can't work without it.
  Returns 200 (Healthy) or 503 (Unhealthy), so a monitoring tool can act on the status alone. 
- **Rate limiting:** Registration and login share a rate limit of 10 requests per minute, returning 429 when exceeded.
  This is to slow down mass account creation and password guessing, hence why the queue limit is 0. 

## Possible improvements

- TODO
- Rate limiting: per ip address, add ma 3 tries for password guessing, fix for tests The limit is shared by all
  clients; partitioning it per IP address would stop one client from using up the limit for everyone.
- Cant edit course after its been

## Use of AI

I used Claude as an AI-assistant throughout this project: to make sure I included all the exam requirements, 
to help save time writing code I had already structured beforehand, writing the seeder data, explain concepts,
suggest improvements to my own code, and review the code for possible bugs or typing errors.

What AI helped with:
- Discussing code-first vs. database-first
- Writing .gitignore
- Adding Docker .yml-file for easy setup, changing port due to conflict, registering the correct db for the tests
- JWT and authorization policies - creating tokens on login, and help with how to create the CourseOwner and 
RegistrationOwner policies
- Setting up a global exception handler and documenting the error codes in Swagger
- Moving the API into its own folder when adding the test project
- Discussing rate-limiting options
- Writing the .http examples I prompted 
- Explaining the unit test concepts and showing me an example I used as a scaffold for further tests
- Reviews and debugging: Finding wrong comparisons, typos, faulty route names and reviewing the tests

**How AI affected the solution:** It sped up the setup-process and aided in debugging. It helped me with the issue of registering
for a course again after canceling, suggesting adding ActiveParticipantUserId with a unique index to allow re-registration.

**What I assessed, changed or developed further myself:** 
- I wanted to create policies for CourseOwner and RegistrationOwner. I got a suggestion from AI where an instructor 
  got through when the course was null, and the service handled the null exception. This means an instructor passes the 
  policy without fulfilling it, so I changed this so the null check is in the policy, it checks the course/registration anyway to 
  find the id. 
- To add /health to Swagger, AI suggested the use of minimal APIs, but I decided to go with a controller to match the 
  rest of the project layout. 

**Errors and limitations:** I did not let AI make any changes in the project, only give me suggestions. It could not build or run
the project, so I had to test everything myself. I made these choices deliberately, to have full control and ownership over the 
code. The AI made multiple faulty suggestions, including suggestions that directly go against the exam's wording. It also suggested
locking the course row with raw SQL in the service to avoid going over max capacity, but all queries should be in LINQ. 
I learned not to rely 100% on AI to make sure all the requirements for the exam were met, and to think about exactly
what I want my methods to achieve. 


