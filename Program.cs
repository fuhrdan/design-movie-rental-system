//*****************************************************************************
//** 1912. Design Movie Rental System                               leetcode **
//*****************************************************************************
//** A movie waits upon the shelf, its price a guiding hand,                 **
//** We rent and drop with careful steps, as queries make demand.            **
//** Through ordered lists the titles flow, precise and fair they go,        **
//** A system tuned to serve us well, with logic’s steady glow.              **
//*****************************************************************************

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>
#include <stdbool.h>

#define MAXM 10001          // movie id range: 1..10000 -> use index by movie
#define HASH_SIZE (1<<18)   // ~262k; plenty for up to 1e5 entries
#define HASH_MASK (HASH_SIZE-1)

// Node stored in heaps
typedef struct {
    int shop;
    int movie;
    int price;
    int version;
} Node;

// Hash table entry for (shop,movie)
typedef struct {
    long long key;   // shop * MAXM + movie
    int price;
    int version;     // increments on rent/drop
    char used;       // 0/1
    char rented;     // 0 = available, 1 = rented
} HashEntry;

typedef struct {
    HashEntry* table;
    int size;
} HashMap;

// Simple min-heap
typedef struct {
    Node* data;
    int size;
    int cap;
} Heap;

typedef struct {
    Heap** in;    // per-movie heaps (available)
    Heap* out;    // rented heap
    HashMap* map; // (shop,movie) -> price/version/rented
    int n;
} MovieRentingSystem;

/* ---------- HashMap implementation ---------- */
static inline unsigned long long mix64(unsigned long long x) {
    // splitmix-style mix
    x += 0x9e3779b97f4a7c15ULL;
    x = (x ^ (x >> 30)) * 0xbf58476d1ce4e5b9ULL;
    x = (x ^ (x >> 27)) * 0x94d049bb133111ebULL;
    x = x ^ (x >> 31);
    return x;
}

HashMap* hashCreate() {
    HashMap* h = malloc(sizeof(HashMap));
    h->size = HASH_SIZE;
    h->table = calloc(HASH_SIZE, sizeof(HashEntry));
    return h;
}

static inline int hashIdx(long long key) {
    unsigned long long v = mix64((unsigned long long)key);
    return (int)(v & HASH_MASK);
}

// Returns pointer to entry (existing or newly created)
HashEntry* hashPut(HashMap* h, long long key, int price) {
    int idx = hashIdx(key);
    while (h->table[idx].used && h->table[idx].key != key) {
        idx = (idx + 1) & HASH_MASK;
    }
    if (!h->table[idx].used) {
        h->table[idx].used = 1;
        h->table[idx].key = key;
        h->table[idx].price = price;
        h->table[idx].version = 0;
        h->table[idx].rented = 0;
    } else {
        // update price if entry already exists
        h->table[idx].price = price;
    }
    return &h->table[idx];
}

HashEntry* hashFind(HashMap* h, long long key) {
    int idx = hashIdx(key);
    while (h->table[idx].used) {
        if (h->table[idx].key == key) return &h->table[idx];
        idx = (idx + 1) & HASH_MASK;
    }
    return NULL;
}

/* ---------- Heap implementation ---------- */
Heap* heapCreate(int cap) {
    Heap* h = malloc(sizeof(Heap));
    h->cap = (cap > 0 ? cap : 4);
    h->data = malloc(sizeof(Node) * h->cap);
    h->size = 0;
    return h;
}

static inline bool nodeLess(const Node* a, const Node* b) {
    if (a->price != b->price) return a->price < b->price;
    if (a->shop != b->shop) return a->shop < b->shop;
    return a->movie < b->movie;
}

void heapPush(Heap* h, Node v) {
    if (h->size == h->cap) {
        h->cap *= 2;
        h->data = realloc(h->data, sizeof(Node) * h->cap);
    }
    int i = h->size++;
    h->data[i] = v;
    while (i > 0) {
        int p = (i - 1) >> 1;
        if (nodeLess(&h->data[i], &h->data[p])) {
            Node tmp = h->data[i]; h->data[i] = h->data[p]; h->data[p] = tmp;
            i = p;
        } else break;
    }
}

Node heapTop(Heap* h) {
    return h->data[0];
}

void heapPop(Heap* h) {
    h->size--;
    if (h->size > 0) {
        h->data[0] = h->data[h->size];
        int i = 0;
        while (1) {
            int l = (i << 1) + 1;
            int r = l + 1;
            int best = i;
            if (l < h->size && nodeLess(&h->data[l], &h->data[best])) best = l;
            if (r < h->size && nodeLess(&h->data[r], &h->data[best])) best = r;
            if (best == i) break;
            Node tmp = h->data[i]; h->data[i] = h->data[best]; h->data[best] = tmp;
            i = best;
        }
    }
}

/* ---------- Helpers ---------- */
static void ensureInHeap(MovieRentingSystem* obj, int movie) {
    if (!obj->in[movie]) obj->in[movie] = heapCreate(8);
}

/* ---------- API functions ---------- */

MovieRentingSystem* movieRentingSystemCreate(int n, int** entries, int entriesSize, int* entriesColSize) {
    MovieRentingSystem* obj = malloc(sizeof(MovieRentingSystem));
    obj->n = n;
    obj->in = calloc(MAXM, sizeof(Heap*)); // lazy create heaps
    obj->out = heapCreate(8);
    obj->map = hashCreate();

    for (int i = 0; i < entriesSize; ++i) {
        int shop = entries[i][0];
        int movie = entries[i][1];
        int price = entries[i][2];
        long long key = (long long)shop * MAXM + movie;
        HashEntry* e = hashPut(obj->map, key, price);
        // initial node pushed to available heap with version 0
        Node nd;
        nd.shop = shop;
        nd.movie = movie;
        nd.price = price;
        nd.version = e->version;
        ensureInHeap(obj, movie);
        heapPush(obj->in[movie], nd);
    }
    return obj;
}

int* movieRentingSystemSearch(MovieRentingSystem* obj, int movie, int* retSize) {
    int* res = malloc(sizeof(int) * 5);
    *retSize = 0;
    Heap* h = obj->in[movie];
    if (!h) return res; // empty

    // tmp storage for re-pushing valid items
    int cap = 8, tcnt = 0;
    Node* tmp = malloc(sizeof(Node) * cap);

    while (h->size > 0 && *retSize < 5) {
        Node t = heapTop(h);
        heapPop(h);
        long long key = (long long)t.shop * MAXM + t.movie;
        HashEntry* e = hashFind(obj->map, key);
        if (e && e->version == t.version && e->rented == 0) {
            // valid available node
            res[*retSize] = t.shop;
            (*retSize)++;
            // save to re-push
            if (tcnt == cap) {
                cap *= 2;
                tmp = realloc(tmp, sizeof(Node) * cap);
            }
            tmp[tcnt++] = t;
        } else {
            // stale or currently rented -> discard
            // (stale nodes should be removed)
        }
    }

    // re-push valid nodes we popped
    for (int i = 0; i < tcnt; ++i) heapPush(h, tmp[i]);

    free(tmp);
    return res;
}

void movieRentingSystemRent(MovieRentingSystem* obj, int shop, int movie) {
    long long key = (long long)shop * MAXM + movie;
    HashEntry* e = hashFind(obj->map, key);
    if (!e) return;
    e->version += 1;
    e->rented = 1;
    Node nd;
    nd.shop = shop;
    nd.movie = movie;
    nd.price = e->price;
    nd.version = e->version;
    heapPush(obj->out, nd);
}

void movieRentingSystemDrop(MovieRentingSystem* obj, int shop, int movie) {
    long long key = (long long)shop * MAXM + movie;
    HashEntry* e = hashFind(obj->map, key);
    if (!e) return;
    e->version += 1;
    e->rented = 0;
    Node nd;
    nd.shop = shop;
    nd.movie = movie;
    nd.price = e->price;
    nd.version = e->version;
    ensureInHeap(obj, movie);
    heapPush(obj->in[movie], nd);
}

int** movieRentingSystemReport(MovieRentingSystem* obj, int* retSize, int** retColSize) {
    int maxk = 5;
    int** ans = malloc(sizeof(int*) * maxk);
    int* cols = malloc(sizeof(int) * maxk);
    *retSize = 0;

    // tmp to re-push valid out-nodes
    int cap = 8, tcnt = 0;
    Node* tmp = malloc(sizeof(Node) * cap);

    Heap* h = obj->out;
    while (h->size > 0 && *retSize < maxk) {
        Node t = heapTop(h);
        heapPop(h);
        long long key = (long long)t.shop * MAXM + t.movie;
        HashEntry* e = hashFind(obj->map, key);
        if (e && e->version == t.version && e->rented == 1) {
            int* row = malloc(sizeof(int) * 2);
            row[0] = t.shop;
            row[1] = t.movie;
            ans[*retSize] = row;
            cols[*retSize] = 2;
            (*retSize)++;
            if (tcnt == cap) {
                cap *= 2;
                tmp = realloc(tmp, sizeof(Node) * cap);
            }
            tmp[tcnt++] = t; // re-push later
        } else {
            // stale or dropped: discard
        }
    }

    // re-push valid popped out-nodes
    for (int i = 0; i < tcnt; ++i) heapPush(h, tmp[i]);

    free(tmp);
    *retColSize = cols;
    return ans;
}

void movieRentingSystemFree(MovieRentingSystem* obj) {
    if (!obj) return;
    if (obj->in) {
        for (int i = 0; i < MAXM; ++i) {
            if (obj->in[i]) {
                free(obj->in[i]->data);
                free(obj->in[i]);
            }
        }
        free(obj->in);
    }
    if (obj->out) {
        free(obj->out->data);
        free(obj->out);
    }
    if (obj->map) {
        free(obj->map->table);
        free(obj->map);
    }
    free(obj);
}
