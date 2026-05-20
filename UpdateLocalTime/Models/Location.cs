using System;
using System.Collections.Generic;
using System.Text;

namespace UpdateLocalTime.Models
{
    public class Location
    {
        public int LocationId { get; set; }
        public string? Name { get; set; }
        public string? PDate { get; set; }
        public string? Coord { get; set; }
        public float Latitude { get; set; }
        public float Longitude { get; set; }
        public int Altitude { get; set; }
        public string? Description { get; set; }
        public string? StyleUrl { get; set; }
        public DateTime RealTime { get; set; }
        public string? Country { get; set; }
        public DateTime? LocalTime { get; set; }
    }
}
