const { World } = require('./world');
const { Pool } = require('pg');
const { setWorldConstructor, setDefaultTimeout, Before, After, AfterAll, AfterStep } = require('@cucumber/cucumber');
const { valideer200Response, valideerProblemDetailsResponse } = require('./responseHelpers');
const { rollbackSqlStatements } = require('./postgresqlHelpers');
const { rollback } = require('./postgresqlHelpers-2');
const fs = require('node:fs');
const Docker = require("dockerode");
const socketPath = process.platform === "win32"
    ? "//./pipe/docker_engine"
    : "/var/run/docker.sock";
const docker = new Docker({ socketPath });

setWorldConstructor(World);

// https://github.com/cucumber/cucumber-js/blob/main/docs/support_files/timeouts.md
setDefaultTimeout(30000);

function persoonAanduidingenVerwijderen(personen) {
    if(personen) {
        for (const persoon of personen) {
            delete persoon.id;
        }
    }
}

After({tags: 'not @fout-case'}, function({ pickle }) {
    // tijdelijk in dan stap toegevoegde persoon aanduiding verwijderen
    persoonAanduidingenVerwijderen(this.context.expected?.personen);

    valideer200Response(this.context, !pickle.tags.map((t) => t.name).includes('@valideer-volgorde'));
});

After({tags: '@fout-case'}, function() {
    valideerProblemDetailsResponse(this.context);
});

AfterAll(async function() {
    if(globalThis.pool === undefined) {
        return;
    }

    globalThis.logger.debug(`end pool. Counts => total: ${globalThis.pool.totalCount}, idle: ${globalThis.pool.idleCount}, waiting: ${globalThis.pool.waitingCount}`);
    await globalThis.pool.end();
    globalThis.logger.debug(`pool ended. Counts => total: ${globalThis.pool.totalCount}, idle: ${globalThis.pool.idleCount}, waiting: ${globalThis.pool.waitingCount}`);
});

Before(async function({ pickle }) {
    this.context.requestIds = [];
    globalThis.scenario = {
        name: pickle.name,
        tags: pickle.tags.map((t) => t.name)
    };

    if(globalThis.logger === undefined) {
        globalThis.logger = this.context.logger;
        globalThis.logger.debug('set global logger');
    }

    if(globalThis.pool === undefined) {
        globalThis.logger.debug('create db pool');
        globalThis.pool = new Pool(this.context.sql.poolConfig);
    }

     if (this.context.dockerContainer !== undefined) {
        const linesBefore = await getContainerLogs(
            this.context.dockerContainer
        );
        this.context.dockerLogLinesBefore = linesBefore.length;
    }

    this.context.baseUrl = this.context.apiUrl;

    const tags = pickle.tags.map((t) => t.name);
    this.context.isStapDocumentatieScenario = tags.includes('@stap-documentatie');
    this.context.isIntegratieScenario = tags.includes('@integratie');
    this.context.isDeprecatedScenario = tags.includes('@deprecated') || this.context.parameters.tagScenariosAsDeprecated ? this.context.parameters.tagScenariosAsDeprecated : false;
    this.context.isAllApiScenario = !tags.includes('@info-api') && !tags.includes('@data-api') && !tags.includes('@gezag-api');
    this.context.isInfoApiScenario = tags.includes('@info-api');
    this.context.isDataApiScenario = tags.includes('@data-api');
    this.context.isGezagApiScenario = tags.includes('@gezag-api');
    this.context.isAllApiAanroep = this.context.parameters.api !== 'info-api' && this.context.parameters.api !== 'data-api' && this.context.parameters.api !== 'gezag-api';
    this.context.isInfoApiAanroep = this.context.parameters.api === 'info-api';
    this.context.isDataApiAanroep = this.context.parameters.api === 'data-api';
    this.context.isGezagApiAanroep = this.context.parameters.api === 'gezag-api';

    globalThis.logger.info(`scenario '${pickle.name}' met tags ${JSON.stringify(tags)} (deprecated: ${this.context.isDeprecatedScenario})`);
});

AfterStep(function({ pickleStep }) {
    switch(pickleStep.type) {
        case 'Context':
        case 'Unknown':
            globalThis.logger.info(`Gegeven ${pickleStep.text}`, this.context.data);
            break;
        case 'Action':
            globalThis.logger.info(`Als ${pickleStep.text}`, {
                headers: this.context.response?.headers,
                body: this.context.response?.data
            });
            break;
        case 'Outcome':
            globalThis.logger.info(`Dan ${pickleStep.text}`, this.context.expected);
            break;
        default:
            globalThis.logger.info(`Unsupported type ${pickleStep.type}`);
            break;
    }
});

After(async function() {
    if (this.context.isStapDocumentatieScenario &&
        !this.context.isIntegratieScenario) {
        return;
    }

    await rollbackDbChanges(this.context, globalThis.pool);

    rollbackTempfiles(this.context);

    await assertExpectedLogLines(this.context, globalThis.logger, globalThis.scenario);
});

async function rollbackDbChanges(context, pool) {
    if (context.data) {
        await rollback(context.sql, context.data);
    }
    else {
        await rollbackSqlStatements(context.sql, context.sqlData, pool);
    }
}

function rollbackTempfiles(context) {
    if(context.gezag !== undefined) {
        fs.writeFileSync(context.gezagDataPath, JSON.stringify([], null, '\t'));
    }
    if(context.downstreamApiResponseHeaders !== undefined){
        fs.writeFileSync(context.downstreamApiDataPath + '/response-headers.json', JSON.stringify({}, null, '\t'));
    }
    if(context.downstreamApiResponseBody !== undefined){
        fs.rmSync(context.downstreamApiDataPath + '/response-body.json');
    }
}

/**
 * Haalt de logregels van een Docker-container op.
 *
 * Leest stdout en stderr, splitst de uitvoer op regels en slaat lege regels over.
 * Een regel met een JSON-logregel (herkenbaar aan `{"@timestamp":`) wordt vanaf
 * die plek afgeknipt en als object teruggegeven. Lukt het parsen niet, dan wordt
 * de fout gelogd en komt de regel als tekst terug.
 *
 * @param {string} containerName - Naam van de container.
 * @returns {Promise<Array<object|string>>} Lijst met logregels: JSON-objecten of tekst.
 */
async function getContainerLogs(containerName) {
    const container = docker.getContainer(containerName);

    const options = {
        follow: false,
        stdout: true,
        stderr: true
    };

    const logs = await container.logs(options);
    const logText = decodeDockerLogStream(logs).toString('utf8');

    return logText
        .split("\n")
        .filter((line) => line.trim() !== "")
        .map((line) => {
            if (line.includes('{"@timestamp":')) {
                line = line.slice(line.indexOf('{"@timestamp":'));

                try {
                    return JSON.parse(line);
                }
                catch (error) {
                    console.log("JSON parse error:", error);
                    console.log(line);
                }
            }

            return line;
        });
}


/**
 * Haalt de logtekst uit de gegevens uit de Docker-stream.
 *
 * Docker zet soms extra informatie voor de logtekst. Deze functie haalt die
 * extra informatie weg en zet de logtekst uit de blokken achter elkaar.
 * Herkent de functie de blokken niet, dan geeft ze de gegevens ongewijzigd terug.
 *
 * @param {Buffer} buffer De gegevens die Docker heeft teruggestuurd.
 * @returns {Buffer} De logtekst, of de oorspronkelijke gegevens als die niet
 *                   als Dockerblokken herkend worden.
 */
  function decodeDockerLogStream(buffer) {
    const frames = [];
    let offset = 0;

     // Lees de Docker-uitvoer stukje voor stukje.
    while (offset + 8 <= buffer.length) {
        const streamType = buffer[offset];
        const reservedBytesAreZero =
            buffer[offset + 1] === 0 &&
            buffer[offset + 2] === 0 &&
            buffer[offset + 3] === 0;

        // De eerste 8 bytes bevatten informatie over het stukje:
        // het uitvoerkanaal en de lengte van de logtekst.
        const frameLength = buffer.readUInt32BE(offset + 4);
        const frameEnd = offset + 8 + frameLength;

        // Controleer of de header klopt en of het hele stukje aanwezig is.
        if (
            ![1, 2].includes(streamType) ||
            !reservedBytesAreZero ||
            frameEnd > buffer.length
        ) {
            // Onverwachte uitvoer: geef de oorspronkelijke gegevens terug.
            return buffer;
        }

        // Bewaar alleen de logtekst, zonder de 8 bytes met Docker-informatie.
        frames.push(buffer.subarray(offset + 8, frameEnd));
        offset = frameEnd;
    }

    // Zet alle logteksten achter elkaar. Bij onvolledige uitvoer: niets aanpassen.
    return offset === buffer.length ? Buffer.concat(frames) : buffer;
}

/**
 * Wacht tot er voor alle Request-ID's logregels in de container staan.
 *
 * Logs komen soms met vertraging binnen. Daarom wordt de containerlog maximaal
 * 10 keer opgehaald, met 100 ms pauze ertussen. Na elke poging wordt gekeken of
 * er voor elk Request-ID minstens één regel is met een passend `trace.id`.
 * Zodra alles gevonden is stopt het wachten. Is na 10 pogingen nog niet alles
 * gevonden, dan wordt teruggegeven wat er op dat moment is.
 *
 * @param {string} containerName - Naam van de container.
 * @param {string[]} requestIds - Request-ID's waarvoor logregels verwacht worden.
 * @returns {Promise<{linesAfter: Array<object|string>, matchingLogLines: object[]}>}
 *   `linesAfter`: alle logregels van de laatste poging.
 *   `matchingLogLines`: alleen de regels waarvan `trace.id` overeenkomt met een Request-ID.
 */
async function waitForRequestLogs(containerName, requestIds) {
    const expectedRequestIds = new Set(requestIds);
    let linesAfter = [];
    let matchingLogLines = [];

    for (let attempt = 0; attempt < 10; attempt++) {
        linesAfter = await getContainerLogs(containerName);

        matchingLogLines = linesAfter.filter(
            (line) =>
                typeof line === 'object' &&
                expectedRequestIds.has(line['trace.id'])
        );

        const foundRequestIds = new Set(
            matchingLogLines.map((line) => line['trace.id'])
        );

        const allRequestIdsFound = [...expectedRequestIds].every(
            (requestId) => foundRequestIds.has(requestId)
        );

        if (allRequestIdsFound) {
            break;
        }

        if (attempt < 9) {
            await new Promise((resolve) => setTimeout(resolve, 100));
        }
    }

    return { linesAfter, matchingLogLines };
}

/**
 * Controleert na een scenario of de container de verwachte logregels heeft
 * geschreven.
 *
 * Doet niets als er geen container, geen Request-ID's of geen beginstand van
 * de log is. Anders wordt er gewacht op de logregels en worden twee dingen
 * gecontroleerd:
 *  1. Er is voor elk Request-ID minstens één logregel.
 *  2. Het aantal nieuwe logregels sinds het begin van het scenario is gelijk aan
 *     het aantal regels met een test-Request-ID + 1, zodat onverwachte extra
 *     regels opvallen.
 *
 * Een afwijking geeft alleen een waarschuwing (`logger.warn`), de test faalt niet.
 *
 * @param {object} context - Cucumber-context van het scenario.
 * @param {object} logger - Logger voor de waarschuwingen.
 * @param {{name: string}} scenario - Het huidige scenario.
 * @returns {Promise<void>}
 */
async function assertExpectedLogLines(context, logger, scenario) {
    if (context.dockerContainer === undefined || 
        context.requestIds === undefined || 
        context.requestIds.length === 0 ||
        context.dockerLogLinesBefore === undefined) return;

    const requestLogResult = await waitForRequestLogs(
        context.dockerContainer,
        context.requestIds
    );

    const dockerLogLinesAfter = requestLogResult.linesAfter;
    const matchingLogLines = requestLogResult.matchingLogLines;
    const dockerLogDelta = dockerLogLinesAfter.length - context.dockerLogLinesBefore;
   
// Nieuwe Dockerregels zonder de Request-ID van dit scenario
    const unmatchedDockerLogLines = dockerLogLinesAfter
      .slice(context.dockerLogLinesBefore)
      .filter((line) =>
          typeof line !== 'object' ||
          !context.requestIds.includes(line['trace.id']));  

    for (const requestId of context.requestIds) {
        const requestMatchingLogLines = matchingLogLines.filter(
            (line) => line['trace.id'] === requestId
        );

    if (requestMatchingLogLines.length === 0) {
        logger.warn(
         `${scenario.name}. geen Dockerlog gevonden voor Request-ID ${requestId}`
        );
    }
  }
    if (dockerLogDelta !== (matchingLogLines.length + 0)) {
        logger.warn(
            `${scenario.name}. Dockerlogtoename ${dockerLogDelta}, ` +
            `regels met test Request-ID ${matchingLogLines.length}`
        );

        logger.warn(
            `${scenario.name}. Dockerlogtoename ${dockerLogDelta}, ` +
            `regels met test Request-ID ${matchingLogLines.length}`,
            { unmatchedDockerLogLines });
        
    }

}
