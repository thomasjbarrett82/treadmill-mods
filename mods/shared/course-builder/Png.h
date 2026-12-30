#pragma once

#include <string>

namespace CourseBuilder
{
    /// Three bytes for each point, line by line from the top.
    struct Image
    {
        int width = 0, height = 0;
        std::string rgb;
    };

    std::string Png(const Image& image);
}
