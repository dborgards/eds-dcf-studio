// Refreshes the copy of CiA's CANopen vendor-ID list that ships inside the application.
//
//   node eng/update-vendor-list.mjs            fetch the list from can-cia.org
//   node eng/update-vendor-list.mjs <file>     take a list that was downloaded by hand
//
// The application itself never fetches the list. A new copy replaces the old one only when it
// is JSON, holds entries, and has not shrunk by more than a tenth: CiA has changed the layout
// before, and a broken download must not empty the list.
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const url = 'https://can-cia.org/services/canopen-vendor-id.json';
const directory = new URL('../src/EdsDcfStudio.Core/Vendors/', import.meta.url);
const listPath = fileURLToPath(new URL('canopen-vendor-id.json', directory));
const datePath = fileURLToPath(new URL('canopen-vendor-id.date', directory));

/** The number of distinct IDs among everything that carries an ID and a company name. */
export function countVendorIds(text) {
  const ids = new Set();
  const visit = (node) => {
    if (Array.isArray(node)) {
      node.forEach(visit);
    } else if (node && typeof node === 'object') {
      const id = node.vendorId ?? node.id;
      const company = node.company ?? node.name;
      if (typeof id === 'string' && /^(0x)?[0-9a-f]{1,8}$/i.test(id.trim()) && typeof company === 'string' && company.trim()) {
        ids.add(Number.parseInt(id.trim().replace(/^0x/i, ''), 16));
      } else {
        Object.values(node).forEach(visit);
      }
    }
  };
  visit(JSON.parse(text));
  return ids.size;
}

async function main() {
  const source = process.argv[2];
  let text;
  if (source) {
    text = readFileSync(source, 'utf8');
  } else {
    const response = await fetch(url);
    if (!response.ok) {
      throw new Error(`${url} answered ${response.status}`);
    }
    text = await response.text();
  }

  const before = countVendorIds(readFileSync(listPath, 'utf8'));
  let after;
  try {
    after = countVendorIds(text);
  } catch (error) {
    throw new Error(`The new list is not JSON (${error.message}); the copy was left as it is.`);
  }
  if (after === 0 || after < before * 0.9) {
    throw new Error(`The new list holds ${after} vendor-IDs, the copy ${before}; the copy was left as it is.`);
  }

  writeFileSync(listPath, text.trim() + '\n');
  writeFileSync(datePath, new Date().toISOString().slice(0, 10) + '\n');
  console.log(`Vendor list updated: ${before} -> ${after} vendor-IDs.`);
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  main().catch((error) => {
    console.error(error.message);
    process.exit(1);
  });
}
