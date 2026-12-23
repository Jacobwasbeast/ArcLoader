#pragma once
#include "../c1/c1gen.h"
#include <cstdio>
#include <string>
#include <unordered_map>
#include <unordered_set>
#include <vector>

class CallDiagnostics final : public c1::Diagnostics
{
    using Method = c1::Method;
    using Path = std::unordered_map<Method*, Method*>;

    std::unordered_map<Method*, std::vector<Method*>> callers;
    std::vector<Method*> missing;
    std::unordered_set<Method*> seen;
    const std::vector<std::string>& ids;

    static std::string describe(Method* method)
    {
        return std::string(c1::fullName(method->owner)) + "::" + method->name;
    }

    std::string owner(Method* method) const
    {
        auto* assembly = method->asmb;
        for (uint32_t i = 0; i < c1::gWorld->mods.count && i < ids.size(); ++i)
            if (c1::gWorld->mods[i] == assembly)
                return ids[i];
        return assembly->assemblyName();
    }

    static std::string chain(Method* method, const Path& next)
    {
        std::string result = describe(method);
        while ((method = next.at(method)))
            result += " -> " + describe(method);
        return result;
    }

    void report(Method* target) const
    {
        Path next{{target, nullptr}};
        std::vector<Method*> work{target};
        bool shared = false;
        std::unordered_set<c1::Assembly*> reported;
        std::vector<Method*> sources;
        for (size_t i = 0; i < work.size(); ++i)
        {
            auto* method = work[i];
            if (method->asmb->isMod)
            {
                if (reported.insert(method->asmb).second)
                    sources.push_back(method);
                continue;
            }
            if (method->replace)
                shared = true;
            auto found = callers.find(method);
            if (found == callers.end())
                continue;
            for (auto* caller : found->second)
                if (next.emplace(caller, method).second)
                    work.push_back(caller);
        }
        for (auto* source : sources)
        {
            const char* severity = shared ? "shared target dependency" : "warning ARC001";
            std::fprintf(shared ? stdout : stderr, "%s : %s: Wii U cannot execute %s. Call path in %s: %s\n", owner(source).c_str(),
                         severity, describe(target).c_str(), source->asmb->assemblyName(), chain(source, next).c_str());
        }
        if (sources.empty())
            std::printf("  Wii U target: unavailable %s (no external mod caller identified)\n", describe(target).c_str());
    }

  public:
    explicit CallDiagnostics(const std::vector<std::string>& modIds) : ids(modIds) {}

    void reference(Method* caller, Method* callee) override
    {
        callers[callee].push_back(caller);
    }

    void unavailable(Method* method) override
    {
        if (seen.insert(method).second)
            missing.push_back(method);
    }

    void report() const
    {
        for (auto* method : missing)
            report(method);
    }
};
