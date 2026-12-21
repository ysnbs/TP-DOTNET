SELECT "m"."Id", "m"."GenreId", "m"."IsAvailable", "m"."Name", "g"."Id", "g"."Name"
FROM "Movies" AS "m"
LEFT JOIN "Genres" AS "g" ON "m"."GenreId" = "g"."Id"