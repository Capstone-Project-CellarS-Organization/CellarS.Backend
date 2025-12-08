using System;
using System.Collections.Generic;

namespace CellarS.Backend.Models.DTO
{
    public class EducatorDashboardResponseDto
    {
        public List<EducatorClassDto> Classes { get; set; } = new();
    }

    public class EducatorClassDto
    {
        public int ClassId { get; set; }
        public string ClassName { get; set; } = string.Empty;
        public int StudentCount { get; set; }
        public int ActiveAssignmentCount { get; set; }
        public decimal AverageCompletionPercent { get; set; }
        public List<EducatorAssignmentDto> Assignments { get; set; } = new();
        public List<EducatorStudentSummaryDto> Students { get; set; } = new();
    }

    public class EducatorAssignmentDto
    {
        public int AssignmentId { get; set; }
        public string BookTitle { get; set; } = string.Empty;
        public string BookAuthor { get; set; } = string.Empty;
        public DateTime AssignedAt { get; set; }
        public DateTime? DueDate { get; set; }
        public string Status { get; set; } = string.Empty;
        public decimal AverageCompletionPercent { get; set; }
    }

    public class EducatorStudentSummaryDto
    {
        public int StudentId { get; set; }
        public string StudentName { get; set; } = string.Empty;
        public decimal OverallCompletionPercent { get; set; }
        public DateTime? LastActivityAt { get; set; }
    }
}
