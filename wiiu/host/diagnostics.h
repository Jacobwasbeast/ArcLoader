#pragma once
#include "../c1/c1target.h"
#include <cstdio>
#include <fstream>
#include <map>
#include <string>
#include <unordered_map>
#include <unordered_set>
#include <vector>

class CallDiagnostics final : public c1::Diagnostics
{
    using Method = c1::Method;
    struct Step
    {
        Method* method;
        uint32_t offset;
    };
    using Path = std::unordered_map<Method*, Step>;
    using Position = std::pair<uint32_t, uint32_t>;
    using Locations = std::map<Position, std::string>;

    std::unordered_map<Method*, std::vector<Step>> callers;
    std::vector<Method*> missing;
    std::unordered_set<Method*> seen;
    const std::vector<std::string>& ids;
    const std::string& image;
    std::unordered_map<c1::Assembly*, Locations> symbols;

    static Locations readSymbols(const std::string& file)
    {
        Locations locations;
        std::ifstream input(file);
        Position point;
        std::string text;
        while (input >> point.first >> point.second && input.get() == ' ' && std::getline(input, text))
        {
            if (!text.empty() && text.back() == '\r')
                text.pop_back();
            locations.emplace(point, text);
        }
        return locations;
    }

    static std::string describe(Method* method)
    {
        return std::string(c1::fullName(method->owner)) + "::" + method->name;
    }

    std::string location(Method* method, const Step& call)
    {
        auto* assembly = method->asmb;
        for (uint32_t i = 0; i < c1::gWorld->mods.count && i < ids.size(); ++i)
        {
            if (c1::gWorld->mods[i] != assembly)
                continue;
            if (!call.method)
                return ids[i];
            auto found = symbols.find(assembly);
            if (found == symbols.end())
                found = symbols.emplace(assembly, readSymbols(image + ".mod" + std::to_string(i) + ".lines")).first;
            const auto& lines = found->second;
            auto point = lines.upper_bound({method->row, call.offset});
            if (point != lines.begin() && (--point)->first.first == method->row)
                return point->second;
            return ids[i];
        }
        return assembly->assemblyName();
    }

    static std::string chain(Method* method, const Path& next)
    {
        std::string result = describe(method);
        while ((method = next.at(method).method))
            result += " -> " + describe(method);
        return result;
    }

    void report(Method* target)
    {
        Path next{{target, {nullptr, 0}}};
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
            for (const Step& caller : found->second)
                if (next.emplace(caller.method, Step{method, caller.offset}).second)
                    work.push_back(caller.method);
        }
        for (auto* source : sources)
        {
            const char* severity = shared ? "shared target dependency" : "warning ARC001";
            std::fprintf(shared ? stdout : stderr, "%s : %s: %s cannot execute %s. Call path in %s: %s\n",
                         location(source, next.at(source)).c_str(), severity, console(), describe(target).c_str(), source->asmb->assemblyName(),
                         chain(source, next).c_str());
        }
        if (sources.empty())
            std::printf("  %s target: unavailable %s (no external mod caller identified)\n", console(), describe(target).c_str());
    }

  public:
    CallDiagnostics(const std::vector<std::string>& modIds, const std::string& woven) : ids(modIds), image(woven)
    {
    }

    void reference(Method* caller, Method* callee) override
    {
        callers[callee].push_back({caller, instruction});
    }

    void unavailable(Method* method) override
    {
        if (seen.insert(method).second)
            missing.push_back(method);
    }

    std::string failureLocation()
    {
        Method* method = failed;
        Step at{method, instruction};
        while (method && !method->asmb->isMod)
        {
            Method* caller = method->requestedBy;
            for (const Step& step : callers[method])
                if (step.method == caller)
                    at = {method, step.offset};
            method = caller;
        }
        return method ? location(method, at) : console();
    }

    static const char* console()
    {
        return c1::gWorld && c1::gWorld->target ? c1::gWorld->target->name : "console";
    }

    void report()
    {
        for (auto* method : missing)
            report(method);
    }
};
