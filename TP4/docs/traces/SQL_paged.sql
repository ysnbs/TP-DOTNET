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