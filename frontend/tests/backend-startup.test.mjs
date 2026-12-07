import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";

const program = await readFile(new URL("../../backend/MediAssist.API/Program.cs", import.meta.url), "utf8");
const infrastructure = await readFile(new URL("../../backend/MediAssist.Infrastructure/DependencyInjection.cs", import.meta.url), "utf8");

test("API startup configures frontend CORS and applies the policy before auth", () => {
  assert.match(program, /Cors:AllowedOrigins/);
  assert.match(program, /WithOrigins\(allowedOrigins\)\.AllowAnyHeader\(\)\.AllowAnyMethod\(\)/);
  assert.ok(program.indexOf('app.UseCors("Frontend")') < program.indexOf("app.UseAuthentication()"));
  assert.ok(program.indexOf("app.UseAuthentication()") < program.indexOf("app.UseAuthorization()"));
});

test("API startup validates JWT configuration and registers application services", () => {
  assert.match(program, /AddAuthentication\(JwtBearerDefaults\.AuthenticationScheme\)/);
  assert.match(program, /AddJwtBearer/);
  assert.match(program, /AddAuthorization\(\)/);
  assert.match(program, /AddApplication\(\)/);
  assert.match(program, /AddInfrastructure\(builder\.Configuration\)/);
  assert.match(program, /at least 32 bytes/);
});

test("infrastructure registers PostgreSQL Identity and the server-side AI client", () => {
  assert.match(infrastructure, /UseNpgsql\(connectionString\)/);
  assert.match(infrastructure, /AddIdentityCore<ApplicationUser>/);
  assert.match(infrastructure, /AddEntityFrameworkStores<MediAssistDbContext>/);
  assert.match(infrastructure, /AddHttpClient<IAiProviderClient, OpenAiClient>/);
});
