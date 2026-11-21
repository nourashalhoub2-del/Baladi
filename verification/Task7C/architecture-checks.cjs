// Source/configuration checks only; no services, databases or credentials are accessed.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const checks = [];
function check(condition, name) {
  assert.ok(condition, name);
  checks.push(name);
  console.log('PASS: ' + name);
}
function files(dir, extension) {
  return fs.readdirSync(path.join(root, dir), { withFileTypes: true }).flatMap(entry => {
    if (['bin', 'obj', 'wwwroot', 'Migrations'].includes(entry.name)) return [];
    const relative = path.join(dir, entry.name);
    return entry.isDirectory() ? files(relative, extension) : entry.name.endsWith(extension) ? [relative] : [];
  });
}
const apps = ['CitizenPortal', 'MunicipalityDesk'];
for (const app of apps) {
  const dir = 'Baladi.' + app;
  const project = read(dir + '/' + dir + '.csproj');
  const program = read(dir + '/Program.cs');
  const config = JSON.parse(read(dir + '/appsettings.json'));
  check(project.includes('Microsoft.NET.Sdk.Web') && project.includes('<TargetFramework>net8.0</TargetFramework>'), app + ': independent .NET 8 web project');
  const references = [...project.matchAll(/<ProjectReference Include="([^"]+)"/g)].map(m => m[1]);
  check(references.length === 1 && references[0].includes('Baladi.SharedContracts'), app + ': references contracts only');
  check(program.includes('AddControllersWithViews()') && program.includes('AddScoped<') && program.includes('AddDbContext<'), app + ': MVC and scoped data/service injection');
  check(program.includes('AddSingleton<IMessagePublisher, RabbitMqPublisher>') && program.includes('AddHostedService<OutboxPublisherService>'), app + ': publisher and dispatcher registered');
  const source = files(dir, '.cs').map(read).join('\n');
  check(!/HttpClient|HttpWebRequest|WebClient/.test(source), app + ': no direct HTTP client in application source');
  check(!Object.hasOwn(config.RabbitMq, 'Password') && project.includes('<UserSecretsId>'), app + ': no RabbitMQ password in committed settings; User Secrets configured');
  check(!/Migrate(?:Async)?\(|EnsureCreated(?:Async)?\(/.test(program), app + ': no automatic database creation or migration');
  const service = read(dir + '/Services/' + (app === 'CitizenPortal' ? 'ReportService' : 'CaseService') + '.cs');
  check(!service.includes('IMessagePublisher') && !service.includes('.PublishAsync('), app + ': request service does not publish directly');
}
const citizenConfig = JSON.parse(read('Baladi.CitizenPortal/appsettings.json'));
const municipalityConfig = JSON.parse(read('Baladi.MunicipalityDesk/appsettings.json'));
check(citizenConfig.ConnectionStrings.CitizenConnection.includes('Database=BaladiCitizenDB;') && municipalityConfig.ConnectionStrings.MunicipalityConnection.includes('Database=BaladiMunicipalityDB;'), 'Distinct default database names and connection keys');
const shared = files('Baladi.SharedContracts', '.cs');
check(shared.length === 3 && !shared.map(read).join('\n').includes('DbContext'), 'Shared project contains only two message types and the status enum');
for (const name of ['RabbitMqConnection.cs', 'RabbitMqPublisher.cs', 'RabbitMqTopology.cs', 'RabbitMqReliabilityTopology.cs', 'ReliableConsumer.cs', 'ConsumerFailurePolicy.cs', 'OutboxPublisherService.cs']) {
  const normalize = s => s.replaceAll('Baladi.MunicipalityDesk', 'Baladi.CitizenPortal').replaceAll('MunicipalityDbContext', 'CitizenDbContext').trim();
  check(normalize(read('Baladi.CitizenPortal/Messaging/' + name)) === normalize(read('Baladi.MunicipalityDesk/Messaging/' + name)), 'Messaging behavior consistent between applications: ' + name);
}
console.log(`PASS: ${checks.length} source/configuration checks. Runtime overrides and deployed infrastructure are not certified.`);
