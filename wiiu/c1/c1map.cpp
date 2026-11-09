#include "c1map.h"

namespace c1
{

struct Line
{
    char* at;
    char* end;

    bool done()
    {
        while (at < end && *at == ' ')
            ++at;
        return at >= end;
    }

    char* word(uint32_t& n)
    {
        while (at < end && *at == ' ')
            ++at;
        char* start = at;
        while (at < end && *at != ' ')
            ++at;
        n = (uint32_t)(at - start);
        return start;
    }

    void cut(char* start, uint32_t n)
    {
        start[n] = 0;
        if (at < end)
            ++at;
    }

    const char* text()
    {
        uint32_t n;
        char* w = word(n);
        if (!n)
            fail("arcmap line is missing a field");
        cut(w, n);
        return w;
    }

    const char* member()
    {
        uint32_t n;
        char* type = word(n);
        if (!n)
            fail("arcmap line is missing a type");
        char* token = word(n);
        if (!n)
            fail("arcmap line is missing a token");
        cut(token, n);
        return type;
    }

    uint32_t hex()
    {
        uint32_t n;
        const char* w = word(n);
        if (!n)
            fail("arcmap line is missing a number");
        if (n == 1 && *w == '-')
            return 0;
        uint32_t v = 0;
        for (uint32_t i = 0; i < n; ++i)
        {
            char c = w[i];
            uint32_t d = c >= '0' && c <= '9' ? (uint32_t)(c - '0') : c >= 'a' && c <= 'f' ? (uint32_t)(c - 'a' + 10) : 99;
            if (d > 15)
                fail("arcmap has a bad hex number");
            v = v * 16 + d;
        }
        return v;
    }

    int32_t dec()
    {
        uint32_t n;
        const char* w = word(n);
        if (!n)
            fail("arcmap line is missing a number");
        if (n == 1 && *w == '-')
            return -1;
        bool negative = *w == '-';
        int32_t v = 0;
        for (uint32_t i = negative ? 1 : 0; i < n; ++i)
        {
            if (w[i] < '0' || w[i] > '9')
                fail("arcmap has a bad decimal number");
            v = v * 10 + (w[i] - '0');
        }
        return negative ? -v : v;
    }

    Vec<uint32_t>* numbers()
    {
        Vec<uint32_t>* list = (Vec<uint32_t>*)alloc(sizeof(Vec<uint32_t>), 4);
        *list = Vec<uint32_t>();
        char* save = at;
        uint32_t count = 0;
        while (!done())
        {
            uint32_t n;
            word(n);
            ++count;
        }
        at = save;
        list->reserve(count);
        while (!done())
            list->push((uint32_t)dec());
        return list;
    }
};

static uint32_t* boxed(uint32_t v)
{
    uint32_t* p = (uint32_t*)alloc(4, 4);
    *p = v;
    return p;
}

const char* memberKey(const char* typeKey, uint32_t token)
{
    Text t;
    t.add(typeKey);
    t.addChar(' ');
    t.addHex(token, 0);
    return t.intern();
}

void parseArcMap(ArcMap& m, const char* source, uint32_t size)
{
    char* text = (char*)alloc(size + 1, 4);
    copyBytes(text, source, size);
    text[size] = 0;
    uint32_t counts[128];
    zeroBytes(counts, sizeof(counts));
    for (uint32_t i = 0; i < size; ++i)
        if ((i == 0 || text[i - 1] == '\n') && (uint8_t)text[i] < 128)
            ++counts[(uint8_t)text[i]];
    m.runtime.reserve(counts['P']);
    m.layout.reserve(counts['L']);
    m.types.reserve(counts['T']);
    m.fields.reserve(counts['F']);
    m.statics.reserve(counts['S']);
    m.threadStatics.reserve(counts['H']);
    m.cctors.reserve(counts['C']);
    m.singletons.reserve(counts['Z']);
    m.arrays.reserve(counts['R']);
    m.methods.reserve(counts['M']);
    m.methodList.reserve(counts['M']);
    m.swaps.reserve(counts['W']);
    m.patches.reserve(counts['X']);
    m.calledSlots.reserve(counts['V']);
    m.calledIface.reserve(counts['I']);
    MapType* types = (MapType*)alloc(counts['T'] * (uint32_t)sizeof(MapType) + 4, 4);
    MapMethod* methods = (MapMethod*)alloc(counts['M'] * (uint32_t)sizeof(MapMethod) + 4, 4);
    uint32_t typeCount = 0, methodCount = 0;

    char* p = text;
    char* end = text + size;
    bool header = false;
    bool finished = false;
    while (p < end)
    {
        char* eol = p;
        while (eol < end && *eol != '\n')
            ++eol;
        *eol = 0;
        Line line{p, eol};
        p = eol + 1;
        if (line.done())
            continue;
        if (!header)
        {
            uint32_t n;
            const char* w = line.word(n);
            if (n != 6 || !sameBytes(w, "ARCMAP", 6) || line.dec() != 1)
                fail("not an ArcLoader map, or the wrong version");
            m.buildHash = line.text();
            line.dec();
            header = true;
            continue;
        }
        char kind = *line.at;
        line.at += 1;
        switch (kind)
        {
            case 'A':
                m.asmIds.push(line.text());
                m.asmFiles.push(line.text());
                break;
            case 'P':
            {
                const char* name = line.text();
                m.runtime.put(name, boxed(line.hex()));
                break;
            }
            case 'L':
            {
                const char* name = line.text();
                m.layout.put(name, boxed((uint32_t)line.dec()));
                break;
            }
            case 'T':
            {
                if (typeCount == counts['T'])
                    fail("arcmap type count changed while reading");
                MapType* t = &types[typeCount++];
                const char* key = line.text();
                t->flags = (uint32_t)line.dec();
                t->size = (uint32_t)line.dec();
                t->rt = line.hex();
                t->vt = line.hex();
                t->vtLen = (uint32_t)line.dec();
                t->slots = line.dec();
                const char* b = line.text();
                t->base = b[0] == '-' && b[1] == 0 ? 0 : b;
                m.types.put(key, t);
                break;
            }
            case 'F':
            {
                const char* key = line.member();
                m.fields.put(key, boxed((uint32_t)line.dec()));
                break;
            }
            case 'S':
            {
                const char* key = line.member();
                uint32_t addr = line.hex();
                if (addr)
                    m.statics.put(key, boxed(addr));
                break;
            }
            case 'H':
            {
                const char* key = line.member();
                MapThreadStatic* s = (MapThreadStatic*)alloc(sizeof(MapThreadStatic), 4);
                s->raw = sameText(line.text(), "raw");
                s->index = (uint32_t)line.dec();
                m.threadStatics.put(key, s);
                break;
            }
            case 'C':
            {
                const char* type = line.text();
                MapCctor* c = (MapCctor*)alloc(sizeof(MapCctor), 4);
                c->state = line.hex();
                c->method = line.text();
                if (c->state)
                    m.cctors.put(type, c);
                break;
            }
            case 'Z':
            {
                const char* type = line.text();
                uint32_t addr = line.hex();
                if (addr)
                    m.singletons.put(type, boxed(addr));
                break;
            }
            case 'R':
            {
                const char* elem = line.text();
                uint32_t addr = line.hex();
                if (addr)
                    m.arrays.put(elem, boxed(addr));
                break;
            }
            case 'M':
            {
                if (methodCount == counts['M'])
                    fail("arcmap method count changed while reading");
                MapMethod* mm = &methods[methodCount++];
                mm->key = line.text();
                mm->addr = line.hex();
                mm->flags = (uint32_t)line.dec();
                mm->index = m.methodList.count;
                mm->inlinedInto = 0;
                m.methodList.push(mm);
                m.methods.put(mm->key, mm);
                break;
            }
            case 'W':
            {
                const char* name = line.text();
                m.swaps.put(name, boxed(line.hex()));
                break;
            }
            case 'X':
            {
                const char* name = line.text();
                uint32_t token = line.hex();
                Vec<uint32_t>* list = (Vec<uint32_t>*)m.patches.get(name);
                if (!list)
                {
                    list = (Vec<uint32_t>*)alloc(sizeof(Vec<uint32_t>), 4);
                    *list = Vec<uint32_t>();
                    m.patches.put(name, list);
                }
                list->push(token);
                break;
            }
            case 'B':
                m.textStart = line.hex();
                m.textEnd = line.hex();
                break;
            case 'Y':
            {
                uint32_t callee = (uint32_t)line.dec();
                if (callee >= m.methodList.count)
                    fail("arcmap inlining edge names an unknown method");
                m.methodList[callee]->inlinedInto = line.numbers();
                break;
            }
            case 'V':
            case 'I':
            {
                const char* key = line.text();
                (kind == 'V' ? m.calledSlots : m.calledIface).put(key, line.numbers());
                break;
            }
            case 'E':
                finished = true;
                break;
            default:
                fail("arcmap has an unknown line kind");
        }
    }
    if (!header || !finished)
        fail("arcmap is truncated");
}

uint32_t mapRuntime(const ArcMap& m, const char* name)
{
    uint32_t* v = (uint32_t*)m.runtime.get(name);
    if (!v || !*v)
        fail("the game has no runtime symbol", name);
    return *v;
}

uint32_t mapLayout(const ArcMap& m, const char* name)
{
    uint32_t* v = (uint32_t*)m.layout.get(name);
    if (!v)
        fail("the arcmap has no layout value", name);
    return *v;
}

bool mapHasSlot(const Map& m, const char* key, uint32_t slot)
{
    Vec<uint32_t>* slots = (Vec<uint32_t>*)m.get(key);
    if (!slots)
        return false;
    for (uint32_t i = 0; i < slots->count; ++i)
        if ((*slots)[i] == slot)
            return true;
    return false;
}

}
