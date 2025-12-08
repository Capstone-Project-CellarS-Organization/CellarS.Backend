using System;
using System.Collections.Generic;
using CellarS.Backend.Models.DTO;
using Microsoft.AspNetCore.Mvc;

namespace CellarS.Backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class EducatorDashboardController : ControllerBase
    {
        [HttpGet("dashboard")]
        [ProducesResponseType(typeof(EducatorDashboardResponseDto), 200)]
        public ActionResult<EducatorDashboardResponseDto> GetDashboard()
        {
            var response = new EducatorDashboardResponseDto
            {
                Classes = new List<EducatorClassDto>
                {
                    new EducatorClassDto
                    {
                        ClassId = 1,
                        ClassName = "ENG4U – Period 2",
                        StudentCount = 3,
                        ActiveAssignmentCount = 2,
                        AverageCompletionPercent = 72.5m,
                        Assignments = new List<EducatorAssignmentDto>
                        {
                            new EducatorAssignmentDto
                            {
                                AssignmentId = 101,
                                BookTitle = "To Kill a Mockingbird",
                                BookAuthor = "Harper Lee",
                                AssignedAt = DateTime.UtcNow.AddDays(-14),
                                DueDate = DateTime.UtcNow.AddDays(7),
                                Status = "Active",
                                AverageCompletionPercent = 68.2m
                            },
                            new EducatorAssignmentDto
                            {
                                AssignmentId = 102,
                                BookTitle = "1984",
                                BookAuthor = "George Orwell",
                                AssignedAt = DateTime.UtcNow.AddDays(-3),
                                DueDate = DateTime.UtcNow.AddDays(21),
                                Status = "Upcoming",
                                AverageCompletionPercent = 0m
                            }
                        },
                        Students = new List<EducatorStudentSummaryDto>
                        {
                            new EducatorStudentSummaryDto
                            {
                                StudentId = 201,
                                StudentName = "Alice Johnson",
                                OverallCompletionPercent = 85.0m,
                                LastActivityAt = DateTime.UtcNow.AddHours(-5)
                            },
                            new EducatorStudentSummaryDto
                            {
                                StudentId = 202,
                                StudentName = "Mohammed Khan",
                                OverallCompletionPercent = 60.0m,
                                LastActivityAt = DateTime.UtcNow.AddDays(-1)
                            },
                            new EducatorStudentSummaryDto
                            {
                                StudentId = 203,
                                StudentName = "Sarah Lee",
                                OverallCompletionPercent = 72.0m,
                                LastActivityAt = DateTime.UtcNow.AddHours(-12)
                            }
                        }
                    },
                    new EducatorClassDto
                    {
                        ClassId = 2,
                        ClassName = "ENG3C – Period 1",
                        StudentCount = 2,
                        ActiveAssignmentCount = 1,
                        AverageCompletionPercent = 54.0m,
                        Assignments = new List<EducatorAssignmentDto>
                        {
                            new EducatorAssignmentDto
                            {
                                AssignmentId = 201,
                                BookTitle = "The Great Gatsby",
                                BookAuthor = "F. Scott Fitzgerald",
                                AssignedAt = DateTime.UtcNow.AddDays(-10),
                                DueDate = DateTime.UtcNow.AddDays(5),
                                Status = "Active",
                                AverageCompletionPercent = 54.0m
                            }
                        },
                        Students = new List<EducatorStudentSummaryDto>
                        {
                            new EducatorStudentSummaryDto
                            {
                                StudentId = 301,
                                StudentName = "David Chen",
                                OverallCompletionPercent = 58.0m,
                                LastActivityAt = DateTime.UtcNow.AddHours(-3)
                            },
                            new EducatorStudentSummaryDto
                            {
                                StudentId = 302,
                                StudentName = "Emma Rodriguez",
                                OverallCompletionPercent = 50.0m,
                                LastActivityAt = DateTime.UtcNow.AddDays(-2)
                            }
                        }
                    }
                }
            };

            return Ok(response);
        }
    }
}
