#pragma once

#include "Core/Course.h"
#include "Core/Places.h"
#include "Core/WalkMap.h"

namespace WitcherRun
{
    /// Makes courses of about 2, 5 and 10 km from one signpost to the next, as far as one can walk between them. The same ones each
    /// time, so that an unfinished one can be resumed. Takes some seconds.
    std::vector<Course> Tours(const std::string& world, const std::vector<Place>& places, const WalkMap& map, const std::atomic<bool>& cancel);
}
