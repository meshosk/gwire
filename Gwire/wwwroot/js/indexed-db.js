// Parts and schemes saved locally ("parts" and "schemes", by file name) and the editor's records ("editor", by key).
let database;

function openDatabase() {
    return new Promise((resolve, reject) => {
        const request = indexedDB.open("gwire", 1);
        request.onupgradeneeded = () => {
            request.result.createObjectStore("parts", { keyPath: "file" });
            request.result.createObjectStore("schemes", { keyPath: "file" });
            request.result.createObjectStore("editor", { keyPath: "key" });
        };
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
    });
}

/** Runs one request and returns its result after the transaction is written; a full storage rejects here. */
async function run(store, mode, createRequest) {
    database ??= openDatabase();
    let connection;
    try {
        connection = await database;
    } catch (error) {
        // Try to open it again next time.
        database = undefined;
        throw error;
    }

    return new Promise((resolve, reject) => {
        const transaction = connection.transaction(store, mode);
        const request = createRequest(transaction.objectStore(store));
        transaction.oncomplete = () => resolve(request.result);
        transaction.onabort = () => reject(transaction.error);
    });
}

export function getAll(store) {
    return run(store, "readonly", items => items.getAll());
}

/** Like getAll, but without the JSON content, so a list of schemes does not pass all of them to .NET. */
export async function getAllInfos(store) {
    return (await getAll(store)).map(({ content, ...info }) => info);
}

export async function get(store, key) {
    return await run(store, "readonly", items => items.get(key)) ?? null;
}

export async function exists(store, key) {
    return await run(store, "readonly", items => items.count(key)) > 0;
}

export async function put(store, item) {
    await run(store, "readwrite", items => items.put(item));
}

export async function remove(store, key) {
    await run(store, "readwrite", items => items.delete(key));
}

/** Asks the browser not to delete the data when it runs out of space. Not awaited: Firefox asks the user. */
export function requestPersistence() {
    navigator.storage?.persist?.();
}
