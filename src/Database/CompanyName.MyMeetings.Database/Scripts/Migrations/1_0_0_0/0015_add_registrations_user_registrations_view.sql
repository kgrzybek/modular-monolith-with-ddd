-- The Registrations module reads [registrations].[v_UserRegistrations] (UsersCounter, UserRegistrationProvider),
-- but 0001 created the view as [users].[v_UserRegistrations] and 0014 added only the module's message tables.
CREATE VIEW [registrations].[v_UserRegistrations]
AS
SELECT
    [UserRegistration].[Id],
    [UserRegistration].[Login],
    [UserRegistration].[Email],
    [UserRegistration].[FirstName],
    [UserRegistration].[LastName],
    [UserRegistration].[Name],
    [UserRegistration].[StatusCode],
    [UserRegistration].[Password]
FROM [registrations].[UserRegistrations] AS [UserRegistration]
