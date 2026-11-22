-- Read-only: run before AlignAuthStringLengths, on the actual upgrade copy.
-- This result must be empty. Never truncate legacy data automatically.
SELECT 'Users.Username' AS Field, Id, CHAR_LENGTH(Username) AS ActualLength, 100 AS AllowedLength FROM Users WHERE CHAR_LENGTH(Username)>100
UNION ALL SELECT 'Users.Email',Id,CHAR_LENGTH(Email),150 FROM Users WHERE CHAR_LENGTH(Email)>150
UNION ALL SELECT 'Users.PasswordHash',Id,CHAR_LENGTH(PasswordHash),255 FROM Users WHERE CHAR_LENGTH(PasswordHash)>255
UNION ALL SELECT 'UserProfiles.FullName',Id,CHAR_LENGTH(FullName),150 FROM UserProfiles WHERE CHAR_LENGTH(FullName)>150
UNION ALL SELECT 'UserProfiles.Phone',Id,CHAR_LENGTH(Phone),20 FROM UserProfiles WHERE CHAR_LENGTH(Phone)>20
UNION ALL SELECT 'UserProfiles.Gender',Id,CHAR_LENGTH(Gender),20 FROM UserProfiles WHERE CHAR_LENGTH(Gender)>20
UNION ALL SELECT 'UserProfiles.AvatarUrl',Id,CHAR_LENGTH(AvatarUrl),500 FROM UserProfiles WHERE CHAR_LENGTH(AvatarUrl)>500
UNION ALL SELECT 'UserProfiles.Address',Id,CHAR_LENGTH(Address),255 FROM UserProfiles WHERE CHAR_LENGTH(Address)>255
UNION ALL SELECT 'UserProfiles.City',Id,CHAR_LENGTH(City),100 FROM UserProfiles WHERE CHAR_LENGTH(City)>100
UNION ALL SELECT 'Roles.Description',Id,CHAR_LENGTH(Description),255 FROM Roles WHERE CHAR_LENGTH(Description)>255
UNION ALL SELECT 'Permissions.Name',Id,CHAR_LENGTH(Name),100 FROM Permissions WHERE CHAR_LENGTH(Name)>100
UNION ALL SELECT 'Permissions.Description',Id,CHAR_LENGTH(Description),255 FROM Permissions WHERE CHAR_LENGTH(Description)>255
UNION ALL SELECT 'Sports.Name',Id,CHAR_LENGTH(Name),100 FROM Sports WHERE CHAR_LENGTH(Name)>100
UNION ALL SELECT 'Sports.IconUrl',Id,CHAR_LENGTH(IconUrl),500 FROM Sports WHERE CHAR_LENGTH(IconUrl)>500
UNION ALL SELECT 'Sports.Status',Id,CHAR_LENGTH(Status),30 FROM Sports WHERE CHAR_LENGTH(Status)>30;
