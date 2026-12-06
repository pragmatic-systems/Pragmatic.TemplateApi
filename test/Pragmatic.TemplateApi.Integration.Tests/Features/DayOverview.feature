Feature: DayOverview

Feature test for the AI day overview endpoint.

@day-overview @api
Scenario: Overview of a light day
	Given We have user 'Dave' with claims 'ReadWrite'
	When We are connecting as 'Dave'
	And We create 3 tasks with increasing due dates
	When We request the day overview
	Then The response should be 200 OK
	And The overview should contain the LLM summary
	And The overview should not flag a busy day
	And The response should report 3 open tasks
	And The LLM should have received exactly 3 todo items
	And The LLM should have received the 3 oldest tasks

@day-overview @api
Scenario: Overview of a busy day uses only the 5 oldest tasks
	Given We have user 'Alice' with claims 'ReadWrite'
	When We are connecting as 'Alice'
	And We create 7 tasks with increasing due dates
	When We request the day overview
	Then The response should be 200 OK
	And The overview should flag a busy day
	And The response should report 7 open tasks
	And The LLM should have received exactly 5 todo items
	And The LLM should have received the 5 oldest tasks
	And The LLM should not have received task 'Task 7'

@day-overview @api
Scenario: LLM service failure surfaces as 503
	Given We have user 'Dave' with claims 'ReadWrite'
	When We are connecting as 'Dave'
	And We create 3 tasks with increasing due dates
	When We request the day overview while the LLM service fails
	Then The response should be 503 Service Unavailable
	And The response should explain the LLM service is unavailable

@day-overview @api
Scenario: Anonymous access is rejected
	When We are connecting anonymously
	And We request the day overview
	Then The response should be 401 Unauthorized
