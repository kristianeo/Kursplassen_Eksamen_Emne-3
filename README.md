# Kursplassen API

An API for managing courses. 

Anyone can:
- see a list of published courses that haven't started yet
- see the details of a course, including the number of registrations and available spots
- register as a new user, who always gets the participant role

Registered users (participants and instructors) can:
- log in with their email and password and receive a token, which is used for the endpoints below

The courses:
- have a limited capacity of at least 1, and each active registration reserves one spot
- must end after they start, and must have a title and a location
- can be Draft, Published or Cancelled; a new course can only be created as Draft or Published
- cannot be deleted while they have active registrations

An instructor can:
- create courses, and automatically becomes their owner
- edit their own courses that haven't started yet, including cancelling them
  (the capacity cannot be lowered below the number of active registrations)
- delete their own courses that have no active registrations
- not edit or delete other instructors' courses

A participant can:
- register for published courses that haven't started and aren't full
- have only one active registration per course
- see their own registrations, including cancelled ones, with course information
- cancel their own registrations, which frees the spot and lets them register again later
- not see or cancel other participants' registrations

## Contents

- [Prerequisites](#prerequisites)
- [Running the solution](#running-the-solution)
- [Database setup and migrations](#database-setup-and-migrations)
- [API documentation and examples](#api-documentation-and-examples)
- [Tests](#tests)
- [Design choices](#design-choices)
- [Possible improvements](#possible-improvements)
- [Use of AI](#use-of-ai)
- [Reflection](#reflection)

## Prerequisites

- .NET 10 SDK
- Docker Desktop (for the MySQL database)

## Running the solution

1. Start the database from the repository root:

   ```bash
   docker compose up -d --wait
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

- I chose a code-first approach for the database, as this allowed me to write the models based on the ER diagram and
generate the database matching the types and constraints. I prefer this approach compared to writing the raw SQL. 
Any changes to the schema are documented in the migrations, which makes it easier to keep track. 
- The database is created and seeded automatically in Development, and the integration tests create the same schema 
from the same model in the in-memory database.
- Manual alternative (creates the tables, without starting the API):

  ```bash
  dotnet tool install --global dotnet-ef
  dotnet ef database update --project Kursplassen_Eksamen_Emne-3
  ```

- Reset the database (deletes all data, then reseeds on the next start):

  ```bash
  docker compose down -v
  docker compose up -d --wait
  ```

## API documentation and examples

- Swagger UI: http://localhost:5053/swagger
- OpenAPI document: http://localhost:5053/openapi/v1.json
- Example requests: `Kursplassen_Eksamen_Emne-3/Kursplassen_Eksamen_Emne-3.http`

## Tests

The test data (seeded data) is based on Vedlegg 1 of the exam, and all seeded users have the password `Test1234!`.

| Name | Email | Role |
|---|---|---|
| Ida Hansen | ida@example.com | Instructor |
| Omar Ali | omar@example.com | Instructor |
| Nora Berg | nora@example.com | Participant |
| Emil Olsen | emil@example.com | Participant |
| Sara Nilsen | sara@example.com | Participant |
| Jonas Lund | jonas@example.com | Participant |


The ids for the test data are fixed, so they stay the same every time the database is seeded.

- **Unit tests:** Cover the business rules in the services. They use an in-memory version of the database, a fake. 
  - AuthService: The password hasher is mocked with Moq, and the configuration is stubbed. The tests check that registration
  gives the participant role and stores a hashed password, that an email already in use throws a `ConflictException` (409), 
  and that a wrong email or password throws an `UnauthorizedException` (401).
  - CourseService: Tests deleting a course with active registrations, and lowering the capacity below the number of
  active registrations, both throw a `ConflictException` (409).
  - RegistrationService: Tests cancelling an already cancelled registration, and that cancelling a registration frees up the spot. 
- **Integration tests:** Call the API through WebApplicationFactory without the production database. They cover the public course 
  list, authentication (401), role-based authorization (403) and validation errors (400).
- **Known limitations:** 
  - Registering for a course uses a transaction in the service layer, meaning the endpoint only works on a relational database. This 
  is done to make sure a course with one spot left doesn't overfill with two simultaneous requests. Thus, some important rules 
  have no automated tests, but are instead tested manually with the .http file:
    - Registering for a full course
    - Registering twice for the same course
    - Simultaneous requests for the same course (tested with two parallel requests from the terminal in the video)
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
- Run the three login requests and paste each token at the top of the file at their respective places (e.g. Ida login => idaToken)
- Test the requests top to bottom. 
  - When creating a new course as Ida, paste the id at the top of the file under @newCourseId. 
  - When registering Jonas for the Python course, paste the id at the top under @jonasRegistration.

## Design choices

- **Architecture:** Controllers handle HTTP, a service layer holds the business logic, and dependency injection connects them. 
  DTOs keep entities and sensitive fields out of the API's requests and responses.
- **Authentication and authorization:** Login checks the email and the hashed password, and returns a JSON Web 
  Token with the user's id and role. The endpoints use the roles directly, or through the CourseOwner or RegistrationOwner 
  policies.   
- **Error handling:** All errors are returned as `ProblemDetails`. A global exception handler maps the custom
  exceptions (validation, not found, conflict, unauthorized and forbidden) to the correct status code and message,
  and failed authorization is routed through the same handler. Invalid request bodies get ASP.NET's built-in
  validation response, which lists each invalid field. Unexpected errors return a generic 500 without stack
  traces or internal details.
- **Logging:** Structured logging with message templates, so ids are stored as separate fields. Business
  events (registrations, logins, course changes) are logged in the services, and errors centrally in the
  exception handler. No passwords, tokens or personal data are logged.
- **Health check:** `/health` checks that the API can reach its database, since the API can't work without it.
  Returns 200 (Healthy) or 503 (Unhealthy), so a monitoring tool can act on the status alone. 
- **Rate limiting:** Registration and login share a rate limit of 10 requests per minute, returning 429 when exceeded.
  This is to slow down mass account creation and password guessing. Requests over the limit are rejected straight away 
  (queue limit 0) instead of waiting. 

## Possible improvements

- **Rate limiting per IP address:** the limit is currently shared by all users, so one user can use up the
  limit for everyone, or a lot of traffic can set it off. A stricter limit for failed logins would help against
  password guessing.
- **Automated tests for course registrations:** since the endpoint uses a transaction, it can't run on the in-memory database.
  Testing against a real MySQL in a throwaway container could be a possible solution.
- **Partial updates:** a `PATCH` endpoint would let instructors change single fields without sending the whole course.
- **Managing instructors:** instructors only come from the seed data. An admin endpoint for promoting users to
  instructor would be needed in a real system.
- **View course details:** `GET /api/courses/{courseId}` shows details for any course with a valid id, including
  drafts and cancelled courses. This is so users can see their past courses, and instructors their drafts and cancelled 
  courses. A possible solution is to only show unpublished courses to their owner, using a policy-based check. 
- **Changing the status of a course with active registrations:** an instructor can edit the status of a course to Draft or 
  Cancelled, while there are active registrations. The registrations then stay active on a non-active course. A solution
  could be to block the change to Draft, and cancel the active registrations when cancelling, also notifying the participants.

## Use of AI

I used Claude as an AI assistant throughout this project: to save time writing code I had already planned, to write the 
seeder data, to explain concepts, to suggest improvements to my own code, and to review the code for bugs and typos. 

What AI helped with:
- Discussing code-first vs. database-first
- Writing .gitignore
- Adding Docker .yml-file for easy setup, changing port due to conflict, registering the correct database for the tests
- JWT and authorization policies - creating tokens on login, and help with how to create the CourseOwner and 
RegistrationOwner policies
- Setting up a global exception handler and documenting the error codes in Swagger
- Discussing rate-limiting options
- Writing the .http examples I prompted 
- Setting up the template for a universal logger method, to clean up the code where the logger is used 
- Explaining the unit test concepts and showing me an example I used as a scaffold for further tests
- Reviews and debugging: Finding wrong comparisons, typos, faulty route names and reviewing the tests
- Writing the README.md template, and helping with formulating my own words for better clarity

**How AI affected the solution:** It sped up the setup process and aided in debugging. It helped me with the issue of registering
for a course again after cancelling, suggesting adding ActiveParticipantUserId with a unique index to allow re-registration.
It showed me ways to clean up and organize the code better, for example with the universal logging and exception handlers. 

**What I assessed, changed or developed further myself:** 
- I wanted to create policies for CourseOwner and RegistrationOwner. In the AI suggestion, a user passed the policy
  when the course/registration didn't exist, and the service threw 404. Since the policy already looks up the
  course/registration, I made it return 404 itself, so the policy only succeeds when the user is the owner.
- To add /health to Swagger, AI suggested the use of minimal APIs, but I decided to go with a controller to match the 
  rest of the project layout.
- I removed the transaction from user registration after working out that the unique index on email already
  prevents duplicates. This made the code simpler and the registration logic possible to unit test.

**Errors and limitations:** I did not let AI make any changes in the project, only give me suggestions. It could not build or run
the project, so I had to test everything myself. I made these choices deliberately, to have full control and ownership over the 
code. The AI made multiple faulty suggestions, including suggestions that directly go against the exam's wording. It also suggested
locking the course row with raw SQL in the service to avoid going over max capacity, but all queries should be in LINQ to
match the rest of the code. I learned not to rely 100% on AI to make sure all the requirements for the exam were met, and 
to think about exactly what I want my methods to achieve. 

## Reflection

The exam gave me a good overview of how the parts of a REST API fit together, from the data model to
authentication, error handling, logging and testing. I chose code-first from the ER diagram, and followed the
exam's rules closely, for example by making CourseOwner and RegistrationOwner policies instead of roles. The
hardest part was preventing overbooking with simultaneous requests: the transaction I used only works on a
relational database, so those rules had to be tested manually instead of with the in-memory tests. Next time
I would write the README while building the application, and not at the end. 

I did not reuse any code from earlier assignments. 

